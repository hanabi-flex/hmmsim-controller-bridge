using System;
using System.Collections.Generic;

namespace MetroBridge
{
	public sealed class PowerHistory
	{
		private string observed;
		private int consecutive;
		private int direction;
		public string Position { get; private set; }

		public string Update(string raw)
		{
			if(raw!=observed || consecutive==0)
			{
				observed=raw;
				consecutive=1;
				return Position;
			}
			if(consecutive>=2) return Position;
			consecutive++;
			if(raw=="TRANSITION") return Position;
			string next=raw;
			if(raw=="P0/P4")
			{
				if(Position=="P1") next="P0";
				else if(Position=="P3" || Position=="P5") next="P4";
				else if(Position=="P2") next=direction<0?"P0":direction>0?"P4":null;
				else if(Position=="P0" || Position=="P4") next=Position;
				else next=null;
			}
			int previous=Array.IndexOf(Calibration.Power,Position);
			int current=Array.IndexOf(Calibration.Power,next);
			if(current<0) direction=0;
			else if(previous>=0 && previous!=current) direction=Math.Sign(current-previous);
			Position=next;
			return Position;
		}
		public void SynchronizeP0(string raw)
		{
			if(raw!="P0/P4") throw new InvalidOperationException("P0 위치와 일치하는 HID 보고서가 아닙니다.");
			observed=raw;
			consecutive=2;
			Position="P0";
			direction=0;
		}
	}
	public class Engine
	{
		private readonly Calibration calibration;
		private readonly Profile profile;
		private readonly int delay;
		private readonly Stable<string> power = new Stable<string>(), brake = new Stable<string>();
		private readonly PowerHistory history=new PowerHistory();
		private readonly Dictionary<string,Stable<bool>> stableButtons = new Dictionary<string,Stable<bool>>();
		private readonly Dictionary<string,ButtonState> buttons = new Dictionary<string,ButtonState>();
		public string Power, Brake, StableBrake, RawPower;
		public string StablePower { get { return power.Value; } }
		public Tuple<decimal,int> Output;
		public bool Valid;
		public bool NeedsPowerSync { get {return calibration.HidLeftPriority && RawPower=="P0/P4" && Power==null;} }
		public Engine(Calibration calibration,Profile profile,int delay)
		{
			calibration.Validate();
			profile.Validate();
			this.calibration=calibration;
			this.profile=profile;
			this.delay=delay;
			foreach (var name in Calibration.Buttons)
			{
				stableButtons[name]=new Stable<bool>();
				buttons[name]=new ButtonState();
			}
		}
		public void SynchronizeP0(Snapshot snapshot,long now)
		{
			if(!calibration.HidLeftPriority) throw new InvalidOperationException("이 장치는 P0 보정을 지원하지 않습니다.");
			history.SynchronizeP0(calibration.Decode(snapshot.Pattern,Calibration.Power));
			power.Update("P0",now,0);
		}
		public void Update(Snapshot snapshot,long now)
		{
			RawPower=calibration.Decode(snapshot.Pattern,Calibration.Power);
			if(calibration.HidLeftPriority && RawPower==null && snapshot.HidReport!=null &&
				(snapshot.HidReport[1]&1)==0 && snapshot.HidReport[3]==127)
				RawPower="TRANSITION";
			Power=calibration.HidLeftPriority?history.Update(RawPower):RawPower;
			Brake=calibration.Decode(snapshot.Pattern,Calibration.Brake);
			power.Update(RawPower=="TRANSITION"?power.Value:Power,now,delay);
			if(Brake==null && calibration.HidLeftPriority && snapshot.HidReport!=null)
			{
				// The measured additional positions and shared transition code are unassigned in Metro.
				brake.Update(brake.Value,now,delay);
				Brake="무단("+ (snapshot.HidReport[1]&0xF0).ToString("X2") +")";
			}
			else brake.Update(Brake,now,delay);
			StableBrake=brake.Value;
			Valid=power.Ready && brake.Ready && power.Value!=null && brake.Value!=null &&
				(!calibration.HidLeftPriority || Power!=null);
			Output=Valid ? profile.Convert(power.Value,brake.Value) : null;
			foreach (string name in Calibration.Buttons)
			{
				var filter=stableButtons[name];
				filter.Update(calibration.Pressed(snapshot.Pattern,name),now,delay);
				if (filter.Ready) buttons[name].Update(filter.Value);
			}
		}
		public void DiscardPendingPulses()
		{
			foreach(var button in buttons.Values) button.DiscardPulse();
		}
		public string Frame(Dictionary<string,string> gui)
		{
			if (!Valid) return null;
			var state=new Dictionary<string,string>(gui);
			foreach (var name in Calibration.Buttons)
			{
				Mapping mapping=profile.Mappings[name];
				if (mapping.Key!="" && stableButtons[name].Ready) state[mapping.Key]=buttons[name].Send(mapping);
			}
			return Protocol.Frame(Output.Item1,Output.Item2,state);
		}
	}
}



