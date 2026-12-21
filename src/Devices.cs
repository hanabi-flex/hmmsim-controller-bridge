using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MetroBridge
{
	public sealed class Joystick : IInput, IDisposable
	{
		public const string SupportedHardware = "vid_0925&pid_8888";
		[StructLayout(LayoutKind.Sequential)]
		private struct InterfaceData
		{
			public int Size;
			public Guid Class;
			public int Flags;
			public IntPtr Reserved;
		}
		[StructLayout(LayoutKind.Sequential)]
		private struct Caps
		{
			public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst=17)] public ushort[] Reserved;
			public ushort LinkCount, InputButtonCaps, InputValueCaps, InputDataIndices,
				OutputButtonCaps, OutputValueCaps, OutputDataIndices, FeatureButtonCaps, FeatureValueCaps, FeatureDataIndices;
		}
		[DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
		[DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)] private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr hwnd, uint flags);
		[DllImport("setupapi.dll", SetLastError=true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr data, ref Guid guid, uint index, ref InterfaceData item);
		[DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)] private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData item, IntPtr detail, uint size, out uint required, IntPtr data);
		[DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
		[DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
		[DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
		[DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
		[DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, out Caps caps);
		[DllImport("hid.dll")] private static extern bool HidD_SetNumInputBuffers(SafeFileHandle handle, uint count);
		[DllImport("kernel32.dll", SetLastError=true)] private static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);

		private FileStream stream;
		private SafeFileHandle handle;
		public uint Id { get; private set; }
		public string Identity { get; private set; }
		public override string ToString() { return "SLPH-00051 / JC-PS101USV (HID) [" + Id + "]"; }
		private Joystick(uint id, string path) { Id=id; Identity=path; }

		public static List<Joystick> Discover()
		{
			var result=new List<Joystick>();
			Guid guid;
			HidD_GetHidGuid(out guid);
			IntPtr set=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,0x12);
			if(set==new IntPtr(-1)) throw new IOException("HID 장치 검색 실패: "+Marshal.GetLastWin32Error());
			try
			{
				for(uint index=0;;index++)
				{
					var item=new InterfaceData {Size=Marshal.SizeOf(typeof(InterfaceData))};
					if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref guid,index,ref item)) break;
					uint size;
					SetupDiGetDeviceInterfaceDetail(set,ref item,IntPtr.Zero,0,out size,IntPtr.Zero);
					if(size==0) continue;
					IntPtr detail=Marshal.AllocHGlobal((int)size);
					try
					{
						Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);
						if(!SetupDiGetDeviceInterfaceDetail(set,ref item,detail,size,out size,IntPtr.Zero)) continue;
						string path=Marshal.PtrToStringUni(IntPtr.Add(detail,4));
						if(path.IndexOf(SupportedHardware,StringComparison.OrdinalIgnoreCase)<0) continue;
						var device=new Joystick((uint)result.Count,path);
						try { device.Open(); result.Add(device); }
						catch(IOException) { }
						finally { device.Dispose(); }
					}
					finally { Marshal.FreeHGlobal(detail); }
				}
			}
			finally { SetupDiDestroyDeviceInfoList(set); }
			return result;
		}
		private void Open()
		{
			if(stream!=null) return;
			handle=CreateFile(Identity,0x80000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
			try
			{
				if(handle.IsInvalid) throw new IOException("HID 장치 연결 실패: "+Marshal.GetLastWin32Error());
				IntPtr data;
				if(!HidD_GetPreparsedData(handle,out data)) throw new IOException("HID 보고서 정보 확인 실패");
				Caps caps;
				try { if(HidP_GetCaps(data,out caps)!=0x110000) throw new IOException("HID 장치 형식 확인 실패"); }
				finally { HidD_FreePreparsedData(data); }
				if(caps.UsagePage!=1 || caps.Usage!=4 || caps.InputLength!=8) throw new IOException("지원하지 않는 HID 보고서 형식");
				HidD_SetNumInputBuffers(handle,128);
				stream=new FileStream(handle,FileAccess.Read,8,true);
			}
			catch { Dispose(); throw; }
		}
		public Snapshot Read()
		{
			try
			{
				Open();
				var report=new byte[8];
				var result=stream.BeginRead(report,0,report.Length,null,null);
				using(var wait=result.AsyncWaitHandle)
				{
					if(!wait.WaitOne(500))
					{
						CancelIoEx(handle,IntPtr.Zero);
						try { stream.EndRead(result); } catch(IOException) { }
						throw new IOException("HID 입력 응답 시간 초과");
					}
					if(stream.EndRead(result)!=report.Length) throw new IOException("HID 보고서 길이가 일치하지 않습니다.");
				}
				return Snapshot.FromHid(report);
			}
			catch { Dispose(); throw; }
		}
		public void Dispose()
		{
			if(stream!=null) { stream.Dispose(); stream=null; }
			if(handle!=null) { handle.Dispose(); handle=null; }
		}
	}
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


