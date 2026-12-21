using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading;

public static class HidProbe
{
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
		[MarshalAs(UnmanagedType.ByValArray,SizeConst=17)] public ushort[] Reserved;
		public ushort LinkCount, InputButtonCaps, InputValueCaps, InputDataIndices,
			OutputButtonCaps, OutputValueCaps, OutputDataIndices, FeatureButtonCaps, FeatureValueCaps, FeatureDataIndices;
	}
	[DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
	[DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern IntPtr SetupDiGetClassDevs(ref Guid guid,string enumerator,IntPtr hwnd,uint flags);
	[DllImport("setupapi.dll",SetLastError=true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set,IntPtr data,ref Guid guid,uint index,ref InterfaceData item);
	[DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set,ref InterfaceData item,IntPtr detail,uint size,out uint required,IntPtr data);
	[DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
	[DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
	[DllImport("hid.dll",SetLastError=true)] private static extern bool HidD_GetPreparsedData(SafeFileHandle handle,out IntPtr data);
	[DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
	[DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data,out Caps caps);
	public static int Main(string[] args)
	{
		string match=args.Length>0?args[0]:"vid_0925&pid_8888";
		int samples=args.Length>1?Int32.Parse(args[1]):10;
		Guid guid;HidD_GetHidGuid(out guid);
		IntPtr set=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,0x12);
		if(set==new IntPtr(-1))throw new IOException("SetupDiGetClassDevs: "+Marshal.GetLastWin32Error());
		try
		{
			for(uint index=0;;index++)
			{
				var item=new InterfaceData {Size=Marshal.SizeOf(typeof(InterfaceData))};
				if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref guid,index,ref item))break;
				uint size;
				SetupDiGetDeviceInterfaceDetail(set,ref item,IntPtr.Zero,0,out size,IntPtr.Zero);
				IntPtr detail=Marshal.AllocHGlobal((int)size);
				try
				{
					Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);
					if(!SetupDiGetDeviceInterfaceDetail(set,ref item,detail,size,out size,IntPtr.Zero))continue;
					string path=Marshal.PtrToStringUni(IntPtr.Add(detail,4));
					if(path.IndexOf(match,StringComparison.OrdinalIgnoreCase)<0)continue;
					Console.WriteLine("HID "+path);
					using(var handle=CreateFile(path,0x80000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero))
					{
						if(handle.IsInvalid)throw new IOException("CreateFile: "+Marshal.GetLastWin32Error());
						IntPtr preparsed;
						if(!HidD_GetPreparsedData(handle,out preparsed))throw new IOException("HidD_GetPreparsedData");
						Caps caps;
						try{if(HidP_GetCaps(preparsed,out caps)!=0x110000)throw new IOException("HidP_GetCaps");}finally{HidD_FreePreparsedData(preparsed);}
						Console.WriteLine("UsagePage="+caps.UsagePage+" Usage="+caps.Usage+" ReportLength="+caps.InputLength);
						using(var stream=new FileStream(handle,FileAccess.Read,caps.InputLength,true))
						{
							for(int n=0;n<samples;n++)
							{
								var buffer=new byte[caps.InputLength];
								var result=stream.BeginRead(buffer,0,buffer.Length,null,null);
								if(!result.AsyncWaitHandle.WaitOne(2000)){Console.WriteLine("No input report within 2s");return 2;}
								int count=stream.EndRead(result);
								Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" "+BitConverter.ToString(buffer,0,count));
							}
						}
					}
					return 0;
				}
				finally{Marshal.FreeHGlobal(detail);}
			}
			Console.WriteLine("No matching HID interface");
			return 1;
		}
		finally{SetupDiDestroyDeviceInfoList(set);}
	}
}
