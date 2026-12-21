using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using MetroBridge;

public class VirtualInput : IInput
{
	public uint Value;
	public Snapshot Read(){return new Snapshot {Buttons=Value,Axes=new uint[6],Pov=65535};}
}
public class Receiver : IOutput
{
	public List<string> Frames=new List<string>();
	public bool Fail;
	public void Write(string frame){if(Fail)throw new IOException("Simulated port failure");Frames.Add(Protocol.Validate(frame));}
	public void Dispose(){}
}
public static class Tests
{
	private static int passed, failed;
	private static void Check(string name,Action test)
	{
		try{test();Console.WriteLine("PASS "+name);passed++;}
		catch(Exception e){Console.WriteLine("FAIL "+name+" "+e.Message);failed++;}
	}
	private static void Equal(object expected,object actual){if(!Object.Equals(expected,actual))throw new Exception("Expected "+expected+", got "+actual);}
	private static void Throws(Action work){try{work();}catch{return;}throw new Exception("Expected exception");}
	private static Calibration Sample()
	{
		var c=new Calibration{Neutral=0,Device="synthetic"};
		for(int i=0;i<6;i++)c.Samples[Calibration.Power[i]]=(uint)i;
		for(int i=0;i<10;i++)c.Samples[Calibration.Brake[i]]=(uint)i<<4;
		for(int i=0;i<5;i++)c.Samples[Calibration.Buttons[i]]=1u<<(8+i);
		return c;
	}
	private static Snapshot Hid(byte primary,byte axis,byte secondary=0xF0)
	{
		return Snapshot.FromHid(new byte[]{0,primary,secondary,axis,0,127,127,65});
	}
	private static void Feed(Engine engine,Snapshot snapshot,ref long now,int samples=10)
	{
		for(int i=0;i<samples;i++){engine.Update(snapshot,now);now+=8;}
	}
	private static void TestHid()
	{
		var calibration=Calibration.MeasuredHid("measured");
		var profile=new Settings().Profiles[1];
		Check("HID all measured masks",()=>{
			calibration.Validate();
			Equal("P0/P4",calibration.Decode(Hid(0xB0,0).Pattern,Calibration.Power));
			Equal("P1",calibration.Decode(Hid(0xB1,255).Pattern,Calibration.Power));
			Equal("P2",calibration.Decode(Hid(0xB0,255).Pattern,Calibration.Power));
			Equal("P3",calibration.Decode(Hid(0xB1,0).Pattern,Calibration.Power));
			Equal("P5",calibration.Decode(Hid(0xB1,127).Pattern,Calibration.Power));
			byte[] brakes={0xB0,0xE0,0xA0,0x70,0x30,0x60,0x20,0xD0,0x90,0x00};
			for(int i=0;i<brakes.Length;i++) Equal(Calibration.Brake[i],calibration.Decode(Hid((byte)(brakes[i]|1),255).Pattern,Calibration.Brake));
			var combined=Hid(0x9F,127,0xF3);
			foreach(var button in Calibration.Buttons) Equal(true,calibration.Pressed(combined.Pattern,button));
		});
		Check("HID ambiguous startup and deliberate synchronization",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			Feed(engine,Hid(0xB0,0),ref now);
			Equal(true,engine.NeedsPowerSync);Equal(null,engine.Frame(new Dictionary<string,string>()));
			Throws(()=>engine.SynchronizeP0(Hid(0xB1,255),now));
			engine.SynchronizeP0(Hid(0xB0,0),now);
			Feed(engine,Hid(0xB0,0),ref now);
			Equal("P0",engine.Power);
			Equal("PowerNotch=0,BrakeNotch=0;",engine.Frame(new Dictionary<string,string>()));
		});
		Check("HID PSFake-like forward and reverse",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			var snapshots=new[]{Hid(0xB0,0),Hid(0xB1,255),Hid(0xB0,255),Hid(0xB1,0),Hid(0xB0,0),Hid(0xB1,127)};
			engine.SynchronizeP0(snapshots[0],now);
			for(int i=0;i<6;i++)
			{
				if(i>0) Feed(engine,Hid(0xB0,127),ref now,40);
				Feed(engine,snapshots[i],ref now);
				Equal(Calibration.Power[i],engine.Power);Equal(profile.Power[i],engine.Output.Item1);
			}
			for(int i=4;i>=0;i--)
			{
				Feed(engine,Hid(0xB0,127),ref now,40);
				Feed(engine,snapshots[i],ref now);
				Equal(Calibration.Power[i],engine.Power);Equal(profile.Power[i],engine.Output.Item1);
			}
		});
		Check("HID unresolved skipped position blocks frame",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			Feed(engine,Hid(0xB0,255),ref now);Equal("P2",engine.Power);
			Feed(engine,Hid(0xB0,0),ref now);Equal(true,engine.NeedsPowerSync);Equal(null,engine.Frame(new Dictionary<string,string>()));
		});
		Check("HID rapid P2 gap uses prior movement direction",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			engine.SynchronizeP0(Hid(0xB0,0),now);
			Feed(engine,Hid(0xB0,0),ref now);
			Feed(engine,Hid(0xB0,255),ref now,2);
			Feed(engine,Hid(0xB0,127),ref now,2);
			Feed(engine,Hid(0xB0,0),ref now);Equal("P4",engine.Power);
			Feed(engine,Hid(0xB1,127),ref now);Equal("P5",engine.Power);
			Feed(engine,Hid(0xB0,255),ref now,2);
			Feed(engine,Hid(0xB0,127),ref now,2);
			Feed(engine,Hid(0xB0,0),ref now);Equal("P0",engine.Power);Equal(0m,engine.Output.Item1);
		});
		Check("HID one-report bounce and rapid observed transitions",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			engine.SynchronizeP0(Hid(0xB0,0),now);
			Feed(engine,Hid(0xB0,0),ref now);
			Feed(engine,Hid(0xB1,0),ref now,1);
			Feed(engine,Hid(0xB0,0),ref now);
			Equal("P0",engine.Power);
			Feed(engine,Hid(0xB1,255),ref now,2);
			Feed(engine,Hid(0xB0,255),ref now,2);
			Feed(engine,Hid(0xB1,0),ref now,2);
			Feed(engine,Hid(0xB0,0),ref now);
			Equal("P4",engine.Power);Equal(3.3m,engine.Output.Item1);
		});
		Check("HID transitional report does not extend output dwell",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			engine.SynchronizeP0(Hid(0xB0,0),now);
			Feed(engine,Hid(0xB0,0),ref now);
			Feed(engine,Hid(0xB1,255),ref now,5);
			Feed(engine,Hid(0xB0,127),ref now,30);
			Equal("P1",engine.Power);Equal(0m,engine.Output.Item1);
			Feed(engine,Hid(0xB1,127),ref now);
			Equal("P5",engine.Power);Equal(4m,engine.Output.Item1);
		});
		Check("HID brake intermediate and EB hold",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			engine.SynchronizeP0(Hid(0xB0,0),now);
			Feed(engine,Hid(0x90,0),ref now);Equal(8,engine.Output.Item2);
			foreach(byte code in new byte[]{0xF0,0xC0,0x80,0x50,0x10,0x40}){Feed(engine,Hid(code,0),ref now);Equal(8,engine.Output.Item2);}
			Feed(engine,Hid(0,0),ref now);Equal(9,engine.Output.Item2);
			Feed(engine,Hid(0xF0,0),ref now);Equal(9,engine.Output.Item2);
		});
		Check("HID reconnect requires new synchronization",()=>{
			var engine=new Engine(calibration,profile,50);long now=0;
			engine.SynchronizeP0(Hid(0xB0,0),now);Feed(engine,Hid(0xB0,0),ref now);
			engine=new Engine(calibration,profile,50);Feed(engine,Hid(0xB0,0),ref now);
			Equal(null,engine.Output);Equal(true,engine.NeedsPowerSync);
		});
	}
	public static int Main(string[] args)
	{
		if(args.Length==1 && args[0]=="devices")
		{
			var devices=Joystick.Discover();foreach(var device in devices)using(device)Console.WriteLine(device+" "+device.Identity+" "+device.Read());
			Console.WriteLine("Devices="+devices.Count);return 0;
		}
		if(args.Length==3 && args[0]=="send")
		{
			using(var output=new SerialOutput(args[1]))
			{
				output.Write(args[2]);Console.WriteLine("Sent "+Protocol.Validate(args[2]));
			}
			return 0;
		}
		if(args.Length==2 && args[0]=="monitor")
		{
			using(var device=Joystick.Discover().First(x=>x.Id==UInt32.Parse(args[1])))
			{
				string previous="";
				while(true)
				{
					string current=device.Read().ToString();
					if(current!=previous){Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" "+current);previous=current;}
				}
			}
		}
		if(args.Length==3 && args[0]=="live")
		{
			int seconds=Int32.Parse(args[1]);
			bool confirmP0=args[2]=="p0";
			using(var device=Joystick.Discover().Single())
			{
				var config=Calibration.MeasuredHid(device.Identity);
				var engine=new Engine(config,new Settings().Profiles[1],50);
				var clock=System.Diagnostics.Stopwatch.StartNew();
				var first=device.Read();
				if(confirmP0) engine.SynchronizeP0(first,0);
				string previous="";
				while(clock.Elapsed.TotalSeconds<seconds)
				{
					var state=device.Read();engine.Update(state,clock.ElapsedMilliseconds);
					string pressed=String.Join("+",Calibration.Buttons.Where(x=>config.Pressed(state.Pattern,x)));
					string current=state+" POWER="+(engine.Power??"UNSYNC")+" BRAKE="+(engine.Brake??"UNKNOWN")+
						" STABLE_BRAKE="+(engine.StableBrake??"UNKNOWN")+" BUTTONS="+pressed+
						" FRAME="+(engine.Frame(new Dictionary<string,string>())??"BLOCKED");
					if(current!=previous){Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" "+current);previous=current;}
				}
			}
			return 0;
		}
		if(args.Length==2 && args[0]=="receive")
		{
			using(var port=new SerialPort(args[1],115200,Parity.None,8,StopBits.One))
			{
				port.Open();port.ReadTimeout=1000;
				Console.WriteLine("Listening "+args[1]+" (Ctrl+C to stop)");
				while(true)
				{
					try{string frame=port.ReadTo(";")+";";Console.WriteLine(Protocol.Validate(frame));}
					catch(TimeoutException){}
					catch(FormatException e){Console.WriteLine("FAIL "+e.Message);}
				}
			}
		}
		var c=Sample();
		Check("calibration all pairs",()=>{c.Validate();for(uint p=0;p<6;p++)for(uint b=0;b<10;b++){uint raw=p|(b<<4)|256;Equal(Calibration.Power[p],c.Decode(raw,Calibration.Power));Equal(Calibration.Brake[b],c.Decode(raw,Calibration.Brake));Equal(true,c.Pressed(raw,"A"));}});
		Check("POV pattern and combinations",()=>{var state=new Snapshot {Buttons=5,Pov=4500,Axes=new uint[6]};Equal(5ul|(3ul<<32),state.Pattern);state.Pov=65535;Equal(5ul,state.Pattern);var sample=Sample();sample.Samples["A"]=1ul<<32;sample.Validate();state.Pov=0;Equal(true,sample.Pressed(state.Pattern,"A"));});
		Check("duplicate calibration",()=>{var invalid=Sample();invalid.Samples["P1"]=0;Throws(invalid.Validate);});
		Check("overlap calibration",()=>{var invalid=Sample();invalid.Samples["B1"]=1;Throws(invalid.Validate);});
		Check("unknown pattern",()=>Equal(null,c.Decode(7,Calibration.Power)));
		Check("integer and fractional",()=>{var p=new Profile();Equal(3m,p.Convert("P4","B0").Item1);p.Fractional=true;p.Power[4]=3.3m;p.Validate();Equal(3.3m,p.Convert("P4","B0").Item1);});
		Check("one handle priority",()=>{var p=new Profile{Single=true};Equal(0m,p.Convert("P5","EB").Item1);Equal(9,p.Convert("P5","EB").Item2);});
		Check("invalid notch",()=>{var p=new Profile();p.Power[0]=5;Throws(p.Validate);Throws(()=>Protocol.Validate("BrakeNotch=10;"));});
		Check("filter transients",()=>{var s=new Stable<string>();s.Update("P0",0,50);s.Update("P0",50,50);s.Update("P1",60,50);s.Update("P2",75,50);Equal("P0",s.Value);s.Update("P2",125,50);Equal("P2",s.Value);});
		Check("button hold toggle pulse",()=>{foreach(var mode in new[]{"Hold","Toggle","Pulse"}){var b=new ButtonState();var m=new Mapping{Mode=mode};b.Update(true);Equal("On",b.Send(m));Equal(mode=="Pulse"?"Off":"On",b.Send(m));b.Update(false);Equal(mode=="Toggle"?"On":"Off",b.Send(m));b.Update(true);Equal(mode=="Toggle"?"Off":"On",b.Send(m));}});
		Check("protocol culture and syntax",()=>{Equal("PowerNotch=2.5,BrakeNotch=0;",Protocol.Frame(2.5m,0,new Dictionary<string,string>()));Throws(()=>Protocol.Validate("PowerNotch=2,5;"));Throws(()=>Protocol.Validate("X=On;"));Throws(()=>Protocol.Validate("PowerNotch=1;BrakeNotch=1;"));});
		Check("settings round trip",()=>{var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");try{var s=new Settings{Calibration=c};s.Save(path);var loaded=Settings.Load(path);Equal(21,loaded.Calibration.Samples.Count);loaded.Save(path);Equal(3,Settings.Load(path).Profiles.Count);}finally{if(File.Exists(path))File.Delete(path);}});
		Check("virtual input and receiver scenario",()=>{var input=new VirtualInput();var receiver=new Receiver();var engine=new Engine(c,new Profile(),50);engine.Update(input.Read(),0);Equal(null,engine.Frame(new Dictionary<string,string>()));engine.Update(input.Read(),50);receiver.Write(engine.Frame(new Dictionary<string,string>()));input.Value=3|(4u<<4);engine.Update(input.Read(),60);engine.Update(input.Read(),110);receiver.Write(engine.Frame(new Dictionary<string,string>()));Equal("PowerNotch=3,BrakeNotch=4;",receiver.Frames[1]);input.Value=7;engine.Update(input.Read(),120);engine.Update(input.Read(),170);Equal(null,engine.Frame(new Dictionary<string,string>()));});
		Check("logical reconnect and output failure",()=>{var engine=new Engine(c,new Profile(),50);var receiver=new Receiver{Fail=true};var input=new VirtualInput();engine.Update(input.Read(),0);engine.Update(input.Read(),50);Throws(()=>receiver.Write(engine.Frame(new Dictionary<string,string>())));engine=new Engine(c,new Profile(),50);receiver.Fail=false;engine.Update(input.Read(),100);Equal(null,engine.Frame(new Dictionary<string,string>()));engine.Update(input.Read(),150);receiver.Write(engine.Frame(new Dictionary<string,string>()));Equal(1,receiver.Frames.Count);});
		TestHid();
		Console.WriteLine("PASS="+passed+" FAIL="+failed);return failed==0?0:1;
	}
}








