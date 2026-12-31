using LIS.Logger;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Test.COM
{
    public partial class Home : Form
    {
        private SerialPort port;
        private TcpClient client;
        private Thread clientThread;
        private readonly Random _random = new Random(1024);
        public Home()
        {
            InitializeComponent();
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                if (rdbSerialPort.Checked)
                {
                    port = new SerialPort(comboBox1.Text)
                    {
                        BaudRate = 9600,
                        DataBits = 8,
                        StopBits = (StopBits)1,
                        Parity = (Parity)0
                    };                    
                    port.Open();
                    port.DataReceived += Port_DataReceived;
                    port.DiscardOutBuffer();
                    port.DiscardInBuffer();
                    this.Invoke((MethodInvoker)delegate
                    {
                        Logger.LogInstance.LogInfo("PORT Connected.");
                    });
                }
                else
                {
                    client = new TcpClient();
                    client.ConnectAsync(txtIPAddress.Text, Convert.ToInt32(txtPortNo.Text));
                    Logger.LogInstance.LogInfo("TCP/IP Connected.");
                }
                btnSend.Enabled = true;
            }
            catch (Exception ex)
            {
                client.Close();
                throw ex;
            }
        }


        private byte[] GenerateG21TestMessage()
        {
            byte[] data = new byte[1025];

            // Initialize message with spaces.
            for (int i = 0; i < data.Length; i++)
                data[i] = (byte)' ';

            // Helper to populate fixed-length fields.
            Action<int, int, string> SetField = (start, length, value) =>
            {
                byte[] bytes = Encoding.ASCII.GetBytes(value);

                if (bytes.Length > length)
                    throw new Exception("Field exceeds defined length: " + value);

                Array.Copy(bytes, 0, data, start, bytes.Length);
            };

            // Start
            data[0] = 0x02;

            // Instrument information
            SetField(1, 10, "#G21##");
            SetField(11, 20, "2009/09/19#10:10:35#");
            SetField(31, 8, "ID:0001#");
            SetField(39, 9, "NO:00001#");
            SetField(48, 11, "ABS##limit#");

            // HbA1c NGSP
            SetField(59, 7, "HbA1c##");
            SetField(66, 6, "00.0##");
            SetField(72, 9, "%########");
            SetField(81, 5, "NGSP#");
            SetField(86, 1, "*");

            // HbA1c IFCC
            SetField(87, 7, "HbA1c##");
            SetField(94, 6, "000.0#");
            SetField(100, 9, "mmol/mol#");
            SetField(109, 5, "IFCC#");
            SetField(114, 1, "*");

            // Fraction records
            string[,] fractions =
            {
        { "HbA1a",  "017#", "0003.1#", "00.3#" },
        { "HbA1b",  "017#", "0003.1#", "02.3#" },
        { "HbF",    "048#", "0018.1#", "01.5#" },
        { "HbLA1c", "048#", "0018.1#", "01.5#" },
        { "HbA1c",  "048#", "0018.1#", "11.5 " },
        { "HbP3",   "048#", "0018.1#", "11.5 " },
        { "HbA0",   "121#", "0128.2#", "86.1#" },
        { "HbA2",   "121#", "0028.2#", "06.1#" },
        { "S-wind.","048#", "0018.1#", "11.5 " },
        { "Unknown","048#", "0018.1#", "11.5 " }
    };

            for (int i = 0; i < fractions.GetLength(0); i++)
            {
                int start = 115 + (i * 27);

                SetField(start, 7, fractions[i, 0]);
                SetField(start + 8, 4, fractions[i, 1]);
                SetField(start + 13, 7, fractions[i, 2]);
                SetField(start + 20, 5, fractions[i, 3]);

                SetField(start + 25, 1, "%");
                SetField(start + 26, 1, "*");
            }

            // Software and patient information
            SetField(385, 8, "1.3.6.A#");
            SetField(393, 20, "xxxxxxxxxxxxxxxxxxx#");
            SetField(413, 20, "xxxxxxxxxxxxxxxxxxx#");
            SetField(433, 4, "024#");

            // Instrument parameters
            SetField(437, 7, "HbA2/F#");
            SetField(444, 7, "1.0000#");
            SetField(451, 7, "+0.5000");
            SetField(458, 7, "0.5000#");
            SetField(465, 7, "2.0000#");
            SetField(472, 5, "40.0#");
            SetField(477, 6, "05.00#");
            SetField(483, 6, "1028.2");

            // Graph information
            SetField(489, 1, "*");
            SetField(490, 6, "GRAPH#");
            SetField(496, 4, "020#");
            SetField(500, 4, "066#");
            SetField(504, 4, "086#");
            SetField(508, 4, "240#");
            SetField(512, 4, "260#");
            SetField(516, 4, "300#");
            SetField(520, 4, "020#");

            // Graph data: 500 placeholder bytes.
            // Actual analyzer graph data will differ.
            for (int i = 524; i < 1024; i++)
                data[i] = (byte)'0';

            // End
            data[1024] = 0x03;
           
            return data;
        }

        private async Task TCP_HL7SendData()
        {
            try
            {
                if (client == null || !client.Connected)
                {
                    client = new TcpClient();
                    await client.ConnectAsync(txtIPAddress.Text, Convert.ToInt32(txtPortNo.Text));
                }

                NetworkStream stream = client.GetStream();
                string msg = textBox1.Text;
                string writemsg = ReplaceSpecialCharecter(msg, false);
                byte[] writeData = Encoding.ASCII.GetBytes(writemsg);
                await stream.WriteAsync(writeData, 0, writeData.Length);
                Logger.LogInstance.LogInfo("Write :" + msg);
                while (true)
                {
                    var data = new byte[10240];
                    int bytesRead = await stream.ReadAsync(data, 0, data.Length);

                    if (bytesRead > 0)
                    {
                        string response = Encoding.ASCII.GetString(data, 0, bytesRead);
                        Logger.LogInstance.LogInfo("Read :" + response);
                    }
                }
            }

            catch (ArgumentNullException ane)
            {
                Logger.LogInstance.LogError("ArgumentNullException : {0}", ane.ToString());
            }
            catch (SocketException se)
            {
                Logger.LogInstance.LogError("SocketException : {0}", se.ToString());
            }
            catch (Exception e)
            {
                Logger.LogInstance.LogError("Unexpected exception : {0}", e.ToString());
            }
            finally
            {
                if (client?.Connected == true)
                {
                    client.Close();
                }
            }

        }

        private async Task TCP_ASTMSendData()
        {
            try
            {
                if (client == null || !client.Connected)
                {
                    client = new TcpClient();
                    await client.ConnectAsync(txtIPAddress.Text, Convert.ToInt32(txtPortNo.Text));
                }

                NetworkStream stream = client.GetStream();
                string msg = textBox1.Text;
                string writemsg = ReplaceSpecialCharecter(msg, false);
                byte[] writeData = Encoding.ASCII.GetBytes(writemsg);
                await stream.WriteAsync(writeData, 0, writeData.Length);
                //string rawmsg = ReplaceSpecialCharecter(writemsg, true);
                Logger.LogInstance.LogInfo("Write :" + msg);
                while (true)
                {
                    var data = new byte[1024];
                    int bytesRead = await stream.ReadAsync(data, 0, data.Length);

                    if (bytesRead > 0)
                    {
                        string response = Encoding.ASCII.GetString(data, 0, bytesRead);
                        Logger.LogInstance.LogInfo("Read :" + response);
                    }
                }
            }

            catch (ArgumentNullException ane)
            {
                Logger.LogInstance.LogError("ArgumentNullException : {0}", ane.ToString());
            }
            catch (SocketException se)
            {
                Logger.LogInstance.LogError("SocketException : {0}", se.ToString());
            }
            catch (Exception e)
            {
                Logger.LogInstance.LogError("Unexpected exception : {0}", e.ToString());
            }
            finally
            {
                if (client?.Connected == true)
                {
                    client.Close();
                }
            }

        }
        /// <summary>
        /// ENQ or (char)5 -enquiry
        /// ACK or (char)6 -acknowledge
        /// STX or (char)2- start of text
        /// ETX or (char)3- end of text
        /// ETB or (char)17- end of text
        /// EOT or (char)4 - end of transmission
        /// NAK or (char)21 - negative acknowledge
        /// DLE or (char)10 - data link escape 
        /// CR	carriage return
        /// </summary>
        private void Port_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            var text = port.ReadExisting().ToString();

            if (text == "" + (char)4)
            {
                text = "<EOT>";
            }
            else if (text == "" + (char)5)
            {
                text = "<ENQ>";
                if (rdbTCPIP.Checked)
                {
                    port.Write("" + (char)6);

                    this.Invoke((MethodInvoker)delegate
                    {
                        Logger.LogInstance.LogInfo("Write :<ACK>");
                    });
                }
            }
            else if (text == "" + (char)6)
            {
                text = "<ACK>";
            }
            else if (text == "" + (char)21)
            {
                text = "<NAK>";
            }
            else
            {
                if (rdbTCPIP.Checked)
                {
                    port.Write("" + (char)6);

                    this.Invoke((MethodInvoker)delegate
                    {
                        Logger.LogInstance.LogInfo("Write :<ACK>");
                    });
                }
            }

            this.Invoke((MethodInvoker)delegate
            {
                Logger.LogInstance.LogInfo("Read :" + text);
            });

        }

        private async void btnSend_Click(object sender, EventArgs e)
        {
            if (rdbSerialPort.Checked)
            {
                var data = textBox1.Text;
                //string result = Encoding.ASCII.GetString(data);
                var response = ReplaceSpecialCharecter(data, false);
                Logger.LogInstance.LogDebug("Write :" + response);
                port.Write(response);
                var text = ReplaceSpecialCharecter(response, false);
                Logger.LogInstance.LogInfo("Write :" + text);
            }
            else
            {
                //test test HL7 uncomment the below method
                //clientThread = new Thread(new ThreadStart(TCP_HL7SendData));
                clientThread = new Thread(new ThreadStart(RunTCPAsyncMethod));
                clientThread.Start();
            }
        }

        private void RunTCPAsyncMethod()
        {
            TCP_HL7SendData().GetAwaiter().GetResult();  // Blocking wait, not recommended
        }
        private string ReplaceSpecialCharecter(string text, bool reverse)
        {
            /*
                <ACK> acknowledge (ASCII Decimal 6).
                {Constants.vbCr} carriage return (ASCII decimal 13).
                <ENQ> enquiry (ASCII Decimal 5).
                <EOT> end of transmission (ASCII decimal 4).
                <ETB> end of transmission block (ASCII Decimal 23). For use only
                <ETX> end of text (ASCII Decimal 3). Required at the end of eachrecord.
                <LF> line feed (ASCII Decimal 10).
                <NAK> negative acknowledge (ASCII Decimal 21).
                <STX> start of text (ASCII Decimal 2).
             */

            Dictionary<string, char> specialCharecters = new Dictionary<string, char>();
            specialCharecters.Add("<ACK>", (char)6);
            specialCharecters.Add("<VT>", (char)11);
            specialCharecters.Add("<FS>", (char)28);
            specialCharecters.Add("<CR>", (char)13);
            specialCharecters.Add("<ENQ>", (char)5);
            specialCharecters.Add("<EOT>", (char)4);
            specialCharecters.Add("<ETB>", (char)23);
            specialCharecters.Add("<ETX>", (char)3);
            specialCharecters.Add("<LF>", (char)10);
            specialCharecters.Add("<NAK>", (char)21);
            specialCharecters.Add("<STX>", (char)2);

            if (!reverse)
            {
                foreach (var key in specialCharecters.Keys)
                {
                    string oldValue = key;
                    string newValue = "" + specialCharecters[key];

                    text = text.Replace(oldValue, newValue);
                }
            }
            else
            {
                foreach (var key in specialCharecters.Keys)
                {
                    string oldValue = "" + specialCharecters[key];
                    string newValue = key;

                    text = text.Replace(oldValue, newValue);
                }
            }
            return text;
        }

        private void Home_Load(object sender, EventArgs e)
        {
            Logger.LogInstance.LogInfo("COM Simulator Started.");
        }

        private void rdbSerialPort_CheckedChanged(object sender, EventArgs e)
        {
            lblIPAddress.Visible = false;
            lblPortNo.Visible = false;
            txtIPAddress.Visible = false;
            txtPortNo.Visible = false;
            label1.Visible = true;
            comboBox1.Visible = true;

        }

        private void rdbTCPIP_CheckedChanged(object sender, EventArgs e)
        {
            lblIPAddress.Visible = true;
            lblPortNo.Visible = true;
            txtIPAddress.Visible = true;
            txtPortNo.Visible = true;
            label1.Visible = false;
            comboBox1.Visible = false;
        }

        private void Home_FormClosed(object sender, FormClosedEventArgs e)
        {
            clientThread?.Abort();
            client?.Close();
        }
    }
}
