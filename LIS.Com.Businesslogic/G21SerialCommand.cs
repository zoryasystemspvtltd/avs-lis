using LIS.DtoModel;
using LIS.DtoModel.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LIS.Com.Businesslogic
{    
    public class G21SerialCommand : SerialCommand
    {       
        private readonly IDictionary<string, string> parameterCodeMap;

        public G21SerialCommand(PortSettings settings) : this(settings, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))
        {
        }

        public G21SerialCommand(PortSettings settings, IDictionary<string, string> parameterCodeMap) : base(settings)
        {
            this.parameterCodeMap = parameterCodeMap ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public override async Task DataReceived()
        {
            sInputMsg = string.Empty; // Reseting global value
            var input = port.ReadExisting();
            Logger.Logger.LogInstance.LogDebug("G21 DataReceived input '{0}'", input);

            sInputMsg = string.Format("{0}{1}", sInputMsg, input);
            try
            {
                if (sInputMsg.EndsWith(((char)3).ToString())) // Ending of string <ETX>
                {
                    //Logger.Logger.LogInstance.LogInfo("Read: '{0}'", sInputMsg);                    
                    //string commandText = sInputMsg.TrimStart((char)2).TrimEnd((char)3);
                    await Identify(sInputMsg);
                    sInputMsg = string.Empty; // Reseting global value
                }
            }
            catch (Exception ex)
            {
                Logger.Logger.LogInstance.LogException("G21SerialCommand DataReceived method exception", ex);
            }

        }

        /// <summary>
        /// Parses a complete G21 frame and saves mapped results to LIS.
        /// </summary>
        public override async Task Identify(string message)
        {
            try
            {
                Logger.Logger.LogInstance.LogDebug("Identify method excuted.");
                if (string.IsNullOrEmpty(message))
                    throw new ArgumentException("G21 message is empty.");

                byte[] frame = Encoding.GetEncoding(28591).GetBytes(message);

                G21ResultMessage result = G21ResultParser.Parse(frame);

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
            Logger.Logger.LogInstance.LogDebug("SaveG21Results method excuted.");
            List<TestResultDetails> details = new List<TestResultDetails>();

            AddMappedResult(details, "HbA1c_NGSP", result.HbA1cNGSP);
            AddMappedResult(details, "HbA1c_IFCC", result.HbA1cIFCC);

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

            var testResult = new TestResult
            {
                ResultDate = DateTime.Now,
                SampleNo = result.SampleId
            };

            var lisResult = new Result
            {
                TestResult = testResult,
                ResultDetails = details
            };
            Logger.Logger.LogInstance.LogDebug("G21 Result posted to API for SampleNo: " + testResult.SampleNo);
            await LisContext.LisDOM.SaveTestResult(lisResult);

        }

        private void AddMappedResult(IList<TestResultDetails> details, string analyzerParameterName, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            string lisParameterCode;

            if (!parameterCodeMap.TryGetValue(analyzerParameterName, out lisParameterCode) || string.IsNullOrWhiteSpace(lisParameterCode))
            {
                details.Add(new TestResultDetails
                {
                    LISParamCode = analyzerParameterName,
                    ParamValue = value.Trim()
                });
            }
            else
            {
                details.Add(new TestResultDetails
                {
                    LISParamCode = lisParameterCode,
                    ParamValue = value.Trim()
                });
            }
        }

        /// <summary>
        /// The supplied G21 document does not define an LIS-to-analyzer
        /// order-download message. Do not send the DXC700 "S " format.
        /// </summary>
        public override Task SendOrderData(string sampleId, string sampleNo)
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

        private static string GetField(byte[] data, int start, int length)
        {
            if (data == null || start < 0 || length < 0 || start + length > data.Length)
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
