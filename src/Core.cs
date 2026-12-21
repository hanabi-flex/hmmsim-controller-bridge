using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Runtime.Serialization.Json;

namespace MetroBridge
{
	public class Snapshot
	{
		public uint Buttons;
		public uint Pov;
		public uint[] Axes;
		public byte[] HidReport;
		public static Snapshot FromHid(byte[] report)
		{
			if(report==null || report.Length!=8 || report[0]!=0)
				throw new FormatException("지원하지 않는 HID 보고서입니다.");
			uint buttons=(uint)(((report[1]&8)>>3)|((report[1]&4)>>1)|((report[1]&2)<<1));
			buttons|=(uint)((report[2]&2)<<2);
			buttons|=(uint)((report[2]&1)<<4);
			return new Snapshot {HidReport=(byte[])report.Clone(), Buttons=buttons,Pov=65535,Axes=new uint[]{report[3],report[4],report[5],report[6]}};
		}
		public ulong Pattern
		{
			get
			{
				if(HidReport!=null) return BitConverter.ToUInt64(HidReport,0);
				uint directions=0;
				switch (Pov)
				{
					case 0: directions=1; break;
					case 4500: directions=3; break;
					case 9000: directions=2; break;
					case 13500: directions=6; break;
					case 18000: directions=4; break;
					case 22500: directions=12; break;
					case 27000: directions=8; break;
					case 31500: directions=9; break;
				}
				return Buttons | ((ulong)directions<<32);
			}
		}
		public override string ToString()
		{
			if(HidReport!=null) return "HID="+BitConverter.ToString(HidReport);
			return String.Format("Buttons={0:X8} POV={1} Axes={2}", Buttons, Pov, String.Join(", ", Axes));
		}
	}
	public interface IInput
	{
		Snapshot Read();
	}
	public interface IOutput : IDisposable
	{
		void Write(string message);
	}
	public class Calibration
	{
		public ulong? Neutral;
		public Dictionary<string,ulong> Samples = new Dictionary<string,ulong>();
		public string Device = "";
		public bool HidLeftPriority;
		public static readonly string[] Power = {"P0","P1","P2","P3","P4","P5"};
		public static readonly string[] Brake = {"B0","B1","B2","B3","B4","B5","B6","B7","B8","EB"};
		public static readonly string[] Buttons = {"A","B","C","SELECT","START"};
		public static readonly string[] Labels = Power.Concat(Brake).Concat(Buttons).ToArray();
		public ulong Mask(string[] labels)
		{
			ulong mask = 0;
			foreach (string label in labels)
				if (Samples.ContainsKey(label)) mask |= Samples[label] ^ Neutral.GetValueOrDefault();
			return mask;
		}
		public void Validate()
		{
			if (!Neutral.HasValue || Samples == null || Labels.Any(x => !Samples.ContainsKey(x)))
				throw new InvalidOperationException("캘리브레이션이 완성되지 않았습니다.");
			if (Samples["P0"] != Neutral || Samples["B0"] != Neutral)
				throw new InvalidOperationException("P0 및 B0 기준점이 일치하지 않습니다.");
			ulong power = Mask(Power), brake = Mask(Brake), buttons = Mask(Buttons);
			if ((power & brake) != 0 || (power & buttons) != 0 || (brake & buttons) != 0)
				throw new InvalidOperationException("조작부 간 입력 비트가 중복됩니다. 기준 자세와 입력 형식을 확인하세요.");
			foreach (var group in new[] { Power, Brake, Buttons })
			{
				var distinct=group.Select(x => Samples[x]).Distinct().Count();
				bool expectedOverlap=HidLeftPriority && group==Power && Samples["P0"]==Samples["P4"] && distinct==group.Length-1;
				if (distinct!=group.Length && !expectedOverlap)
					throw new InvalidOperationException("동일한 입력 패턴이 등록되었습니다.");
			}
			ulong used = 0;
			foreach (string button in Buttons)
			{
				ulong mask = Samples[button] ^ Neutral.Value;
				if (mask == 0 || (used & mask) != 0)
					throw new InvalidOperationException("물리 버튼 입력이 독립적으로 구분되지 않습니다.");
				used |= mask;
			}
		}
		public string Decode(ulong raw, string[] labels)
		{
			ulong mask=Mask(labels);
			if(HidLeftPriority && labels==Power && Samples["P0"]==Samples["P4"] &&
				(raw & mask)==(Samples["P0"] & mask)) return "P0/P4";
			return labels.FirstOrDefault(x => (Samples[x] & mask)==(raw & mask));
		}
		public static Calibration MeasuredHid(string device)
		{
			var calibration=new Calibration {Device=device,HidLeftPriority=true};
			byte[] powerButtons={0xB0,0xB1,0xB0,0xB1,0xB0,0xB1};
			byte[] powerAxis={0,255,255,0,0,127};
			byte[] brakeCodes={0xB0,0xE0,0xA0,0x70,0x30,0x60,0x20,0xD0,0x90,0x00};
			for(int i=0;i<Power.Length;i++) calibration.Samples[Power[i]]=MeasuredPattern(powerButtons[i],0xF0,powerAxis[i]);
			for(int i=0;i<Brake.Length;i++) calibration.Samples[Brake[i]]=MeasuredPattern(brakeCodes[i],0xF0,0);
			calibration.Samples["A"]=MeasuredPattern(0xB8,0xF0,0);
			calibration.Samples["B"]=MeasuredPattern(0xB4,0xF0,0);
			calibration.Samples["C"]=MeasuredPattern(0xB2,0xF0,0);
			calibration.Samples["SELECT"]=MeasuredPattern(0xB0,0xF2,0);
			calibration.Samples["START"]=MeasuredPattern(0xB0,0xF1,0);
			calibration.Neutral=calibration.Samples["P0"];
			calibration.Validate();
			return calibration;
		}
		private static ulong MeasuredPattern(byte buttons,byte secondary,byte axis)
		{
			return BitConverter.ToUInt64(new byte[]{0,buttons,secondary,axis,0,127,127,65},0);
		}
		public Calibration Copy()
		{
			return new Calibration {Neutral=Neutral,Device=Device,HidLeftPriority=HidLeftPriority,Samples=new Dictionary<string,ulong>(Samples)};
		}
		public bool Pressed(ulong raw, string name)
		{
			ulong mask = Samples[name] ^ Neutral.Value;
			return ((raw ^ Neutral.Value) & mask) == mask;
		}
	}
	public class Stable<T>
	{
		private T candidate;
		private long since;
		private bool started;
		public bool Ready { get; private set; }
		public T Value { get; private set; }
		public void Update(T next, long now, int delay)
		{
			if (!started || !EqualityComparer<T>.Default.Equals(next, candidate))
			{
				candidate = next;
				since = now;
				started = true;
			}
			if (now - since >= delay)
			{
				Value = candidate;
				Ready = true;
			}
		}
	}
	public class Mapping
	{
		public string Key = "";
		public string Active = "On";
		public string Inactive = "Off";
		public string Mode = "Hold";
		public void Validate()
		{
			if (Key == "") return;
			if (!Protocol.Switches.ContainsKey(Key) || !Protocol.Switches[Key].Contains(Active) ||
				!Protocol.Switches[Key].Contains(Inactive) || Active == Inactive ||
				!new[] {"Hold","Toggle","Pulse"}.Contains(Mode))
				throw new InvalidOperationException("버튼 설정 오류: " + Key);
		}
	}
	public class Profile
	{
		public string Name = "투핸들 정수";
		public bool Single;
		public bool Fractional;
		public decimal[] Power = {0,1,2,3,3,4};
		public int[] Brake = {0,1,2,3,4,5,6,7,8,9};
		public Dictionary<string,Mapping> Mappings = Calibration.Buttons.ToDictionary(x => x, x => new Mapping());
		public void Validate()
		{
			if (String.IsNullOrWhiteSpace(Name) || Power == null || Brake == null || Power.Length != 6 || Brake.Length != 10 ||
				Power.Any(x => x < 0 || x > 4 || (!Fractional && x != Decimal.Truncate(x))) || Brake.Any(x => x < 0 || x > 9))
				throw new InvalidOperationException("잘못된 차량 프로필입니다.");
			if (Mappings == null || Calibration.Buttons.Any(x => !Mappings.ContainsKey(x) || Mappings[x] == null))
				throw new InvalidOperationException("버튼 설정이 누락되었습니다.");
			foreach (var m in Mappings.Values) m.Validate();
			var keys = Mappings.Values.Where(x => x.Key != "").Select(x => x.Key);
			if (keys.Distinct().Count() != keys.Count()) throw new InvalidOperationException("버튼 기능이 중복됩니다.");
		}
		public Tuple<decimal,int> Convert(string power, string brake)
		{
			int p = Array.IndexOf(Calibration.Power,power), b = Array.IndexOf(Calibration.Brake,brake);
			if (p < 0 || b < 0) throw new InvalidOperationException("잘못된 핸들 입력");
			return Tuple.Create(Single && b != 0 ? 0m : Power[p], Brake[b]);
		}
	}
	public class Settings
	{
		public Calibration Calibration = new Calibration();
		public List<Profile> Profiles = new List<Profile> {
			new Profile(),
			new Profile {Name="투핸들 소수점 (실기 검증 필요)",Fractional=true,Power=new decimal[]{0,1,1.8m,2.5m,3.3m,4}},
			new Profile {Name="원핸들 정수",Single=true}
		};
		public string Device = "", Port = "", ProfileName = "투핸들 정수";
		public int Interval = 100, Filter = 50;
		public bool AutoConnect, Reconnect, SendOnDisconnect;
		public decimal DisconnectPower = 0;
		public int DisconnectBrake = 9;
		public void Validate()
		{
			if (Calibration == null || Profiles == null || Profiles.Count == 0 || Profiles.Select(x => x.Name).Distinct().Count() != Profiles.Count ||
				!Profiles.Any(x => x.Name == ProfileName) || Interval < 50 || Interval > 100 || Filter < 0 || Filter > 1000 ||
				DisconnectPower < 0 || DisconnectPower > 4 || DisconnectBrake < 0 || DisconnectBrake > 9)
				throw new InvalidOperationException("설정 범위가 잘못되었습니다.");
			foreach (var profile in Profiles) profile.Validate();
		}
		public static Settings Load(string path)
		{
			using (var stream = File.OpenRead(path))
			{
				var value = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
				value.Validate();
				return value;
			}
		}
		public void Save(string path)
		{
			Validate();
			string temp = path + ".tmp";
			using (var stream = File.Create(temp))
				new DataContractJsonSerializer(typeof(Settings)).WriteObject(stream,this);
			if (File.Exists(path)) File.Replace(temp,path,null);
			else File.Move(temp,path);
		}
	}
	public static class Protocol
	{
		public static readonly Dictionary<string,string[]> Switches = Build();
		private static Dictionary<string,string[]> Build()
		{
			var result = new Dictionary<string,string[]>();
			foreach (var key in "DSD HLpS HLpDS TLS BzS3 PanDS PanUS MCBCS MCBOS EPanDS ACMCS PBS 15KS ASOS Klaxon DHS DOSL DCSL DROSL DoorKeyL DOSR DCSR DROSR DoorKeyR".Split(' '))
				result[key] = new[] {"On","Off"};
			result["ADS"] = new[] {"AC","DC"};
			result["ELBCOS"] = new[] {"Normal","Cut"};
			result["Reverser"] = new[] {"Forward","Neutral","Off","Backward"};
			result["WWS"] = new[] {"Reset","Off","On","1","2","3","4"};
			return result;
		}
		public static string Frame(decimal power, int brake, IDictionary<string,string> switches)
		{
			var values = new Dictionary<string,string>(switches);
			values.Add("PowerNotch",power.ToString(CultureInfo.InvariantCulture));
			values.Add("BrakeNotch",brake.ToString(CultureInfo.InvariantCulture));
			return Validate(String.Join(",",values.Select(x=>x.Key+"="+x.Value))+";");
		}
		public static string Validate(string frame)
		{
			if (String.IsNullOrEmpty(frame) || !frame.EndsWith(";")) throw new FormatException("메시지 종료 문자가 없습니다.");
			var seen = new HashSet<string>();
			foreach (string pair in frame.Substring(0,frame.Length-1).Split(','))
			{
				var p = pair.Split('=');
				if (p.Length != 2 || !seen.Add(p[0])) throw new FormatException("잘못된 메시지: " + pair);
				decimal n;
				if (p[0] == "PowerNotch" && Decimal.TryParse(p[1],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n) && n >= 0 && n <= 4) continue;
				if (p[0] == "BrakeNotch" && Decimal.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out n) && n >= 0 && n <= 9) continue;
				if (Switches.ContainsKey(p[0]) && Switches[p[0]].Contains(p[1])) continue;
				throw new FormatException("지원 범위 외 값: " + pair);
			}
			return frame;
		}
	}
	public class ButtonState
	{
		private bool previous, toggled, pending;
		public void Update(bool pressed)
		{
			if (pressed && !previous) { toggled = !toggled; pending = true; }
			previous = pressed;
		}
		public void DiscardPulse() { pending=false; }
		public string Send(Mapping map)
		{
			bool active = map.Mode == "Hold" ? previous : map.Mode == "Toggle" ? toggled : pending;
			pending = false;
			return active ? map.Active : map.Inactive;
		}
	}
}




