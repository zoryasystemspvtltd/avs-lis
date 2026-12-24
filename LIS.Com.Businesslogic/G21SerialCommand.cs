using LIS.DtoModel;
using LIS.DtoModel.Models;
using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LIS.Com.Businesslogic
{
    /// <summary>
    /// Serial communication handler for the G21 analyzer.
    ///
    /// G21 result frame (per supplied protocol):
    ///   STX      : byte 0
    ///   Data     : bytes 1-1023
    ///   ETX      : byte 1024
    ///   Total    : 1025 bytes
    ///
    /// The supplied protocol documents analyzer-to-LIS result transmission.
    /// It does not document an order-download command.
    /// </summary>
    public class G21SerialCommand : SerialCommand
    {
        private const int ExpectedMessageLength = 1025;
        private const byte STX = 0x02;
        private const byte ETX = 0x03;

        private readonly List<byte> receiveBuffer = new List<byte>();
        private readonly object receiveLock = new object();

        // SerialPort.DataReceived can be raised again while an earlier
        // asynchronous handler is still processing a frame. This gate keeps
        // reads and frame processing in order.
        private readonly SemaphoreSlim receiveSemaphore =
            new SemaphoreSlim(1, 1);

        // Keys are the exact names transmitted by G21 after trimming padding.
        // Values must be the corresponding LIS Test Master parameter codes.
        private readonly IDictionary<string, string> parameterCodeMap;

        public G21SerialCommand(PortSettings settings)
            : this(settings, new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase))
        {
        }

        public G21SerialCommand(
            PortSettings settings,
            IDictionary<string, string> parameterCodeMap)
            : base(settings)
        {
            this.parameterCodeMap = parameterCodeMap ??
                new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Reads the currently available bytes and assembles one or more
        /// independent 1025-byte G21 frames. A frame can span multiple
        /// DataReceived events, and one event can contain multiple frames.
        /// </summary>
        public override async Task DataReceived()
        {
            await receiveSemaphore.WaitAsync();

            try
            {
                if (port == null || !port.IsOpen)
                    return;

                int bytesToRead = port.BytesToRead;
                if (bytesToRead <= 0)
                    return;

                byte[] readBuffer = new byte[bytesToRead];
                int bytesRead = port.Read(
                    readBuffer, 0, readBuffer.Length);

                if (bytesRead <= 0)
                    return;

                List<byte[]> completedFrames = new List<byte[]>();

                lock (receiveLock)
                {
                    for (int i = 0; i < bytesRead; i++)
                    {
                        byte currentByte = readBuffer[i];

                        // Ignore data until the beginning of a frame.
                        if (receiveBuffer.Count == 0)
                        {
                            if (currentByte == STX)
                                receiveBuffer.Add(currentByte);

                            continue;
                        }

                        receiveBuffer.Add(currentByte);

                        // Do not use ETX as the sole delimiter. The graph
                        // payload is 500 bytes and may contain 0x03.
                        if (receiveBuffer.Count == ExpectedMessageLength)
                        {
                            byte[] frame = receiveBuffer.ToArray();
                            receiveBuffer.Clear();

                            if (frame[0] == STX &&
                                frame[ExpectedMessageLength - 1] == ETX)
                            {
                                completedFrames.Add(frame);
                            }
                            else
                            {
                                Logger.Logger.LogInstance.LogDebug(
                                    "G21 invalid frame discarded. " +
                                    "Expected STX at byte 0 and ETX at byte 1024.");
                            }
                        }
                    }
                }

                // Process frames sequentially and outside receiveLock.
                foreach (byte[] frame in completedFrames)
                {
                    Logger.Logger.LogInstance.LogInfo(
                        "G21 complete frame received. Length: {0}",
                        frame.Length);

                    // The base class exposes Identify(string). Latin-1 gives
                    // a one-to-one mapping for all possible byte values, so
                    // the original 500-byte graph payload is preserved.
                    string message = Encoding.GetEncoding(28591)
                        .GetString(frame);

                    await Identify(message);
                }
            }
            catch (Exception ex)
            {
                Logger.Logger.LogInstance.LogException(
                    "G21 DataReceived exception:", ex);
            }
            finally
            {
                receiveSemaphore.Release();
            }
        }

        /// <summary>
        /// Parses a complete G21 frame and saves mapped results to LIS.
        /// </summary>
        public override async Task Identify(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(message))
                    throw new ArgumentException("G21 message is empty.");

                byte[] frame = Encoding.GetEncoding(28591)
                    .GetBytes(message);

                G21ResultMessage result = G21ResultParser.Parse(frame);

                Logger.Logger.LogInstance.LogInfo(
                    "G21 result received. Sample ID: '{0}', Sample No: '{1}'",
                    result.SampleId, result.AnalyzerSampleNo);

                Logger.Logger.LogInstance.LogDebug(
                    "G21 Model: '{0}', Date/Time: '{1}', Patient ID: '{2}', Error: '{3}'",
                    result.InstrumentModel,
                    result.AnalysisDateTime,
                    result.PatientId,
                    result.Error);

                Logger.Logger.LogInstance.LogDebug(
                    "G21 HbA1c NGSP: '{0}', HbA1c IFCC: '{1}'",
                    result.HbA1cNGSP,
                    result.HbA1cIFCC);

                foreach (G21Fraction fraction in result.Fractions)
                {
                    Logger.Logger.LogInstance.LogDebug(
                        "G21 fraction: '{0}', value: '{1}', time: '{2}', area: '{3}'",
                        fraction.Name,
                        fraction.Value,
                        fraction.TimeNumber,
                        fraction.AreaNumber);
                }

                // The protocol provides an Error field but does not define
                // its complete semantics. Log it; do not silently discard
                // a result based only on a non-empty Error field.
                if (!string.IsNullOrWhiteSpace(result.Error))
                {
                    Logger.Logger.LogInstance.LogDebug(
                        "G21 analyzer Error field is populated: '{0}'",
                        result.Error);
                }

                await SaveG21Results(result);
            }
            catch (Exception ex)
            {
                Logger.Logger.LogInstance.LogException(
                    "G21 Identify exception:", ex);
            }
        }

        private async Task SaveG21Results(G21ResultMessage result)
        {
            List<TestResultDetails> details =
                new List<TestResultDetails>();

            // These are distinct fields in the G21 protocol.
            AddMappedResult(details, "HbA1c_NGSP", result.HbA1cNGSP);
            AddMappedResult(details, "HbA1c_IFCC", result.HbA1cIFCC);

            // Fraction names are read directly from the fixed-position
            // fraction records in the G21 message.
            foreach (G21Fraction fraction in result.Fractions)
            {
                AddMappedResult(details, fraction.Name, fraction.Value);
            }

            if (!details.Any())
            {
                Logger.Logger.LogInstance.LogDebug(
                    "No G21 results were saved because no parameter mappings " +
                    "were configured. Sample ID: '{0}'.",
                    result.SampleId);
                return;
            }

            foreach (TestResultDetails item in details)
            {
                // The original DXC700 integration stores the analyzer's
                // sample identifier in TestResult.SampleNo. This uses the
                // same convention. Confirm whether G21 Sample ID or Sample
                // NO is the LIS barcode before production deployment.
                var testResult = new TestResult
                {
                    ResultDate = DateTime.Now,
                    SampleNo = result.SampleId,
                    LISTestCode = item.LISParamCode
                };

                var lisResult = new Result
                {
                    TestResult = testResult,
                    ResultDetails = new List<TestResultDetails>
                    {
                        item
                    }
                };

                await LisContext.LisDOM.SaveTestResult(lisResult);

                Logger.Logger.LogInstance.LogDebug(
                    "G21 result saved. Sample ID: '{0}', Parameter: '{1}', Value: '{2}'",
                    result.SampleId,
                    item.LISParamCode,
                    item.ParamValue);
            }
        }

        private void AddMappedResult(
            IList<TestResultDetails> details,
            string analyzerParameterName,
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            string lisParameterCode;

            if (!parameterCodeMap.TryGetValue(
                analyzerParameterName, out lisParameterCode) ||
                string.IsNullOrWhiteSpace(lisParameterCode))
            {
                Logger.Logger.LogInstance.LogDebug(
                    "G21 parameter mapping not configured for '{0}'. Value: '{1}'",
                    analyzerParameterName,
                    value);
                return;
            }

            details.Add(new TestResultDetails
            {
                LISParamCode = lisParameterCode,
                ParamValue = value.Trim()
            });
        }

        /// <summary>
        /// The supplied G21 document does not define an LIS-to-analyzer
        /// order-download message. Do not send the DXC700 "S " format.
        /// </summary>
        public override Task SendOrderData(
            string sampleId, string sampleNo)
        {
            Logger.Logger.LogInstance.LogDebug(
                "G21 order download is not defined in the supplied protocol. " +
                "Sample ID: '{0}', Sample No: '{1}'. No data sent.",
                sampleId,
                sampleNo);

            return Task.CompletedTask;
        }
    }

    public class G21Fraction
    {
        public string Name { get; set; }
        public string TimeNumber { get; set; }
        public string AreaNumber { get; set; }
        public string Value { get; set; }
    }

    public class G21ResultMessage
    {
        public string InstrumentModel { get; set; }
        public string AnalysisDateTime { get; set; }
        public string SampleId { get; set; }
        public string AnalyzerSampleNo { get; set; }
        public string Error { get; set; }

        public string HbA1cNGSP { get; set; }
        public string HbA1cNGSPUnit { get; set; }
        public string HbA1cNGSPStandard { get; set; }

        public string HbA1cIFCC { get; set; }
        public string HbA1cIFCCUnit { get; set; }
        public string HbA1cIFCCStandard { get; set; }

        public string SoftwareVersion { get; set; }
        public string PatientId { get; set; }
        public string Method { get; set; }
        public string TotalArea { get; set; }
        public string GraphData { get; set; }

        public List<G21Fraction> Fractions { get; set; } =
            new List<G21Fraction>();
    }

    public static class G21ResultParser
    {
        public const int MessageLength = 1025;

        private static string GetField(
            byte[] data, int start, int length)
        {
            if (data == null ||
                start < 0 ||
                length < 0 ||
                start + length > data.Length)
            {
                throw new ArgumentOutOfRangeException(
                    "Invalid G21 field position.");
            }

            return Encoding.ASCII.GetString(data, start, length)
                .Trim('#', ' ', '\0');
        }

        public static G21ResultMessage Parse(byte[] data)
        {
            if (data == null || data.Length != MessageLength)
            {
                throw new FormatException(
                    "Invalid G21 message length. Expected 1025 bytes; received " +
                    (data == null ? 0 : data.Length) + ".");
            }

            if (data[0] != 0x02 || data[1024] != 0x03)
            {
                throw new FormatException(
                    "Invalid G21 frame. STX must be at byte 0 and ETX at byte 1024.");
            }

            var result = new G21ResultMessage
            {
                InstrumentModel = GetField(data, 1, 10),
                AnalysisDateTime = GetField(data, 11, 20),
                SampleId = GetField(data, 31, 8),
                AnalyzerSampleNo = GetField(data, 39, 9),
                Error = GetField(data, 48, 11),

                HbA1cNGSP = GetField(data, 66, 6),
                HbA1cNGSPUnit = GetField(data, 72, 9),
                HbA1cNGSPStandard = GetField(data, 81, 5),

                HbA1cIFCC = GetField(data, 94, 6),
                HbA1cIFCCUnit = GetField(data, 100, 9),
                HbA1cIFCCStandard = GetField(data, 109, 5),

                SoftwareVersion = GetField(data, 385, 8),
                PatientId = GetField(data, 413, 20),
                Method = GetField(data, 437, 7),
                TotalArea = GetField(data, 483, 6),

                // Preserve the binary graph payload as hexadecimal text.
                GraphData = BitConverter.ToString(data, 524, 500)
            };

            // Ten 27-byte fraction records, starting at byte 115.
            for (int start = 115; start <= 358; start += 27)
            {
                var fraction = new G21Fraction
                {
                    Name = GetField(data, start, 7),
                    TimeNumber = GetField(data, start + 8, 4),
                    AreaNumber = GetField(data, start + 13, 7),
                    Value = GetField(data, start + 20, 5)
                };

                if (!string.IsNullOrWhiteSpace(fraction.Name))
                    result.Fractions.Add(fraction);
            }

            return result;
        }
    }
}
