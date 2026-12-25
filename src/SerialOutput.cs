using System.IO.Ports;
using System.Text;

namespace MetroBridge
{
	public class SerialOutput : IOutput
	{
		private readonly SerialPort port;
		public SerialOutput(string name)
		{
			port = new SerialPort(name,115200,Parity.None,8,StopBits.One) {Encoding=Encoding.ASCII,WriteTimeout=250,ReadTimeout=250,Handshake=Handshake.None};
			try { port.Open(); } catch { port.Dispose(); throw; }
		}
		public void Write(string message) { port.Write(Protocol.Validate(message)); }
		public void Dispose() { port.Dispose(); }
	}
}
