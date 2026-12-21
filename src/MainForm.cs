using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MetroBridge
{
	public class MainForm : Form
	{
		private readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MetroBridge","settings.json");
		private Settings settings=new Settings();
		private readonly TabControl tabs=new TabControl {Dock=DockStyle.Fill};
		private readonly ComboBox devices=Combo(), ports=Combo(), profiles=Combo(), dsd=Combo(), reverser=Combo(), calibrationStep=Combo();
		private readonly Label status=Label("연결 대기"), physical=Label("—"), output=Label("—"), buttonStatus=Label("—"), raw=Label("—"), captureStatus=Label("—");
		private readonly TextBox log=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
		private readonly TextBox manual=new TextBox {Width=450,Text="PowerNotch=0,BrakeNotch=0;"};
		private readonly Button connect=new Button {Text="연결",AutoSize=true}, disconnect=new Button {Text="연결 해제",AutoSize=true};
		private readonly Button scan=new Button {Text="새로 고침",AutoSize=true};
		private readonly NumericUpDown interval=new NumericUpDown {Minimum=50,Maximum=100}, filter=new NumericUpDown {Maximum=1000}, lossPower=new NumericUpDown {Maximum=4,DecimalPlaces=1,Increment=0.1m}, lossBrake=new NumericUpDown {Maximum=9};
		private readonly CheckBox auto=new CheckBox {Text="자동 연결",AutoSize=true}, reconnect=new CheckBox {Text="오류 시 재연결",AutoSize=true}, sendLoss=new CheckBox {Text="연결 해제 시 지정 노치 전송",AutoSize=true};
		private readonly System.Windows.Forms.Timer uiTimer=new System.Windows.Forms.Timer {Interval=100};
		private readonly object gate=new object();
		private readonly Stopwatch clock=Stopwatch.StartNew();
		private volatile bool closing;
		private bool requested, connected;
		private Joystick selected;
		private Snapshot latest;
		private Joystick latestDevice;
		private string inputError="", lastFrame="", workerEvent="", lastLogged="", observedStatus="";
		private long stableSince;
		private ulong latestPattern;
		private string manualPending;
		private ulong? syncPattern;
		private readonly Button syncP0=new Button {Text="P0 동기화",AutoSize=true};
		private string logFailure;
		private Dictionary<string,string> gui=new Dictionary<string,string>();
		private Thread thread;
		private TabPage settingsPage;
		private static ComboBox Combo() { return new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=320}; }
		private static Label Label(string text) { return new Label {Text=text,AutoSize=true,Margin=new Padding(6),MaximumSize=new Size(760,0)}; }
		private static Button Button(string text,Action action)
		{
			var button=new Button {Text=text,AutoSize=true,Margin=new Padding(5)};
			button.Click+=(s,e)=>action();
			return button;
		}
		private static void Row(FlowLayoutPanel panel,string name,params Control[] controls)
		{
			var row=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=new Padding(4),Width=780};
			if (name!="") row.Controls.Add(new Label {Text=name,Width=145,TextAlign=ContentAlignment.MiddleLeft,Height=25});
			row.Controls.AddRange(controls);
			panel.Controls.Add(row);
		}
		private FlowLayoutPanel Page(string name)
		{
			var tab=new TabPage(name);
			tabs.TabPages.Add(tab);
			var panel=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(16)};
			tab.Controls.Add(panel);
			return panel;
		}
		public MainForm(bool smoke=false)
		{
			Text="Hmmsim Metro 컨트롤러 브리지";
			Font=new Font("맑은 고딕",10);
			Size=new Size(900,720); MinimumSize=new Size(850,620); StartPosition=FormStartPosition.CenterScreen;
			Controls.Add(tabs);
			try { if(File.Exists(path)) settings=Settings.Load(path); } catch(Exception e) { MessageBox.Show(e.Message,"설정 읽기 오류"); }
			var main=Page("운전");
			Row(main,"입력 장치",devices,scan);
			Row(main,"시리얼 포트",ports);
			Row(main,"차량 프로필",profiles);
			Row(main,"연결 상태",status);
			Row(main,"물리 핸들",physical,syncP0);
			Row(main,"",Label("P0/P4 동기화가 필요하면 실제 P0에서 버튼을 누르세요."));
			Row(main,"출력 노치",output);
			Row(main,"물리 버튼",buttonStatus);
			dsd.Items.AddRange(new object[]{"미전송","On","Off"}); dsd.SelectedIndex=0;
			reverser.Items.AddRange(new object[]{"미전송","Forward","Neutral","Off","Backward"}); reverser.SelectedIndex=0;
			Row(main,"DSD",dsd); Row(main,"역전기",reverser);
			Row(main,"",connect,disconnect);
			var setup=Page("설정");
			settingsPage=tabs.TabPages[1];
			Row(setup,"조작 순서",Label("P0·B0 및 모든 버튼 해제 후 기준점 등록. 역행 등록 시 B0, 제동 등록 시 P0, 버튼 등록 시 P0·B0 유지."));
			Row(setup,"기준점",Button("기준점 새로 등록",()=>CapturePattern(true)),Button("실측 패턴 불러오기",ApplyMeasured));
			calibrationStep.Items.AddRange(Calibration.Labels); calibrationStep.SelectedIndex=0;
			Row(setup,"조작부",calibrationStep,Button("현재 패턴 등록",()=>CapturePattern(false)));
			Row(setup,"등록 상황",captureStatus);
			Row(setup,"차량 프로필",Button("생성",CreateProfile),Button("수정",EditProfile),Button("삭제",DeleteProfile));
			Row(setup,"",Label("편집 창에서 노치 값 및 버튼 동작을 지정합니다."));
			Row(setup,"통신 주기(ms)",interval);
			Row(setup,"안정화 시간(ms)",filter);
			Row(setup,"자동 연결",auto,reconnect);
			Row(setup,"연결 해제",sendLoss);
			Row(setup,"역행 / 제동",lossPower,lossBrake);
			Row(setup,"설정 파일",Button("저장",Save),Button("내보내기",Export),Button("가져오기",Import));
			var debug=new TabPage("디버그"); tabs.TabPages.Add(debug);
			var debugTop=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,Padding=new Padding(8)};
			Row(debugTop,"원시 입력",raw);
			Row(debugTop,"수동 시리얼",manual,Button("전송",Manual));
			Row(debugTop,"입력 테스트",Button("가상 입력/노치 검사",Simulate));
			debug.Controls.Add(log); debug.Controls.Add(debugTop);
			scan.Click+=(s,e)=>RefreshDevices();
			devices.SelectedIndexChanged+=(s,e)=>{
				lock(gate)
				{
					selected=devices.SelectedItem as Joystick; latest=null;latestDevice=null;syncPattern=null;
					if(selected!=null && (settings.Calibration.Device!=selected.Identity || !settings.Calibration.HidLeftPriority))
						settings.Calibration=Calibration.MeasuredHid(selected.Identity);
				}
				ShowCalibration();
			};
			profiles.SelectedIndexChanged+=(s,e)=>{if(profiles.SelectedIndex>=0)lock(gate)settings.ProfileName=profiles.Text;};
			filter.ValueChanged+=(s,e)=>{lock(gate)settings.Filter=(int)filter.Value;};
			syncP0.Click+=(s,e)=>SynchronizeP0();
			connect.Click+=(s,e)=>StartConnection();
			disconnect.Click+=(s,e)=>{ lock(gate) requested=false; };
			dsd.SelectedIndexChanged+=(s,e)=>UpdateGui();
			reverser.SelectedIndexChanged+=(s,e)=>UpdateGui();
			LoadSettings();
			thread=new Thread(Worker) {IsBackground=true,Name="Input and serial"}; thread.Start();
			uiTimer.Tick+=(s,e)=>Render(); uiTimer.Start();
			Shown+=(s,e)=>{ if(!smoke && settings.AutoConnect) StartConnection(); };
			FormClosing+=(s,e)=>{ uiTimer.Stop(); closing=true; lock(gate) requested=false; thread.Join(1500); };
		}
		private void RefreshDevices()
		{
			string previous=(devices.SelectedItem as Joystick)==null?settings.Device:((Joystick)devices.SelectedItem).Identity;
			string port=ports.Text==""?settings.Port:ports.Text;
			devices.Items.Clear(); foreach(var j in Joystick.Discover()) devices.Items.Add(j);
			for(int i=0;i<devices.Items.Count;i++) if(((Joystick)devices.Items[i]).Identity==previous) devices.SelectedIndex=i;
			if(devices.SelectedIndex<0 && devices.Items.Count==1) devices.SelectedIndex=0;
			ports.Items.Clear(); ports.Items.AddRange(SerialPort.GetPortNames().OrderBy(x=>x).ToArray());
			ports.SelectedItem=port;
			if(ports.SelectedIndex<0 && ports.Items.Count>0 && String.IsNullOrEmpty(port)) ports.SelectedIndex=0;
		}
		private void LoadSettings()
		{
			RefreshDevices(); RefreshProfiles(settings.ProfileName);
			interval.Value=settings.Interval; filter.Value=settings.Filter; auto.Checked=settings.AutoConnect; reconnect.Checked=settings.Reconnect;
			sendLoss.Checked=settings.SendOnDisconnect; lossPower.Value=settings.DisconnectPower; lossBrake.Value=settings.DisconnectBrake;
			ShowCalibration();
		}
		private void RefreshProfiles(string name)
		{
			profiles.Items.Clear(); profiles.Items.AddRange(settings.Profiles.Select(x=>x.Name).ToArray()); profiles.SelectedItem=name;
			if(profiles.SelectedIndex<0) profiles.SelectedIndex=0;
		}
		private Profile CurrentProfile() { return settings.Profiles.First(x=>x.Name==profiles.Text); }
		private void ReadSettings()
		{
			settings.Device=selected==null?"":selected.Identity; settings.Port=ports.Text; settings.ProfileName=profiles.Text;
			settings.Interval=(int)interval.Value; settings.Filter=(int)filter.Value; settings.AutoConnect=auto.Checked; settings.Reconnect=reconnect.Checked;
			settings.SendOnDisconnect=sendLoss.Checked; settings.DisconnectPower=lossPower.Value; settings.DisconnectBrake=(int)lossBrake.Value;
			settings.Validate();
		}
		private void Save()
		{
			Guard(()=>{ ReadSettings(); Directory.CreateDirectory(Path.GetDirectoryName(path)); settings.Save(path); Append("설정 저장"); });
		}
		private void Export()
		{
			using(var dialog=new SaveFileDialog {Filter="JSON|*.json",FileName="metro-settings.json"})
				if(dialog.ShowDialog()==DialogResult.OK) Guard(()=>{ReadSettings();settings.Save(dialog.FileName);});
		}
		private void Import()
		{
			using(var dialog=new OpenFileDialog {Filter="JSON|*.json"})
				if(dialog.ShowDialog()==DialogResult.OK) Guard(()=>{var imported=Settings.Load(dialog.FileName);lock(gate)settings=imported;LoadSettings();Save();});
		}
		private void CapturePattern(bool neutral)
		{
			Guard(()=>{
				ulong bits;
				lock(gate)
				{
					if(latest==null || selected==null || latestDevice!=selected || clock.ElapsedMilliseconds-stableSince<Math.Max(200,(int)filter.Value)) throw new InvalidOperationException("입력이 안정된 후 다시 등록하세요.");
					bits=latest.Pattern;
				}
				var c=settings.Calibration.Copy();
				if(neutral) { c=new Calibration {Neutral=bits,Device=selected.Identity,HidLeftPriority=true}; calibrationStep.SelectedIndex=0; }
				else
				{
					if(!c.Neutral.HasValue || c.Device!=selected.Identity) throw new InvalidOperationException("먼저 이 장치의 기준점을 등록하세요.");
					string label=calibrationStep.Text;
					c.Samples[label]=bits;
					var group=Calibration.Power.Contains(label)?Calibration.Power:Calibration.Brake.Contains(label)?Calibration.Brake:Calibration.Buttons;
					if(group.Any(x=>x!=label && c.Samples.ContainsKey(x) && c.Samples[x]==bits && !(c.HidLeftPriority && ((label=="P0" && x=="P4") || (label=="P4" && x=="P0"))))) MessageBox.Show("동일 그룹에 중복 등록된 입력입니다.");
					if(calibrationStep.SelectedIndex<calibrationStep.Items.Count-1) calibrationStep.SelectedIndex++;
				}
				lock(gate)settings.Calibration=c;
				ShowCalibration();
			});
		}
		private void ApplyMeasured()
		{
			Guard(()=>{
				lock(gate)
				{
					if(selected==null) throw new InvalidOperationException("먼저 HID 장치를 선택하세요.");
					settings.Calibration=Calibration.MeasuredHid(selected.Identity);
					syncPattern=null;
				}
				ShowCalibration();
			});
		}
		private void SynchronizeP0()
		{
			Guard(()=>{
				lock(gate)
				{
					if(latest==null || selected==null || latestDevice!=selected || clock.ElapsedMilliseconds-stableSince<200)
						throw new InvalidOperationException("P0에 고정한 후 다시 동기화하세요.");
					settings.Calibration.Validate();
					if(settings.Calibration.Decode(latest.Pattern,Calibration.Power)!="P0/P4")
						throw new InvalidOperationException("역행을 실제 P0 위치로 이동하세요.");
					syncPattern=latest.Pattern;
				}
			});
		}
		private void ShowCalibration()
		{
			captureStatus.Text=settings.Calibration.Samples.Count+"/21 등록";
			try {settings.Calibration.Validate();captureStatus.Text+=" · 유효";} catch(Exception e) {captureStatus.Text+=" · "+e.Message;}
		}
		private void CreateProfile()
		{
			var p=new Profile {Name="새 프로필 "+DateTime.Now.ToString("HHmmss")};
			if(ProfileForm.Edit(p)) {if(settings.Profiles.Any(x=>x.Name==p.Name)){MessageBox.Show("이름 중복");return;} lock(gate)settings.Profiles.Add(p);RefreshProfiles(p.Name);}
		}
		private void EditProfile()
		{
			var old=CurrentProfile();
			var p=new Profile {Name=old.Name,Single=old.Single,Fractional=old.Fractional,Power=(decimal[])old.Power.Clone(),Brake=(int[])old.Brake.Clone(),
				Mappings=old.Mappings.ToDictionary(x=>x.Key,x=>new Mapping {Key=x.Value.Key,Mode=x.Value.Mode,Active=x.Value.Active,Inactive=x.Value.Inactive})};
			if(ProfileForm.Edit(p)) {if(settings.Profiles.Any(x=>x!=old&&x.Name==p.Name)){MessageBox.Show("이름 중복");return;}lock(gate)settings.Profiles[settings.Profiles.IndexOf(old)]=p;RefreshProfiles(p.Name);}
		}
		private void DeleteProfile()
		{
			if(settings.Profiles.Count>1 && MessageBox.Show("선택한 프로필을 삭제할까요?","프로필",MessageBoxButtons.YesNo)==DialogResult.Yes) {lock(gate)settings.Profiles.Remove(CurrentProfile());RefreshProfiles("");}
		}
		private void Guard(Action action) { try {action();} catch(Exception e) {MessageBox.Show(e.Message,"오류");Append(e.Message);} }
		private void UpdateGui()
		{
			lock(gate)
			{
				gui.Clear();
				if(dsd.SelectedIndex>0) gui["DSD"]=dsd.Text;
				if(reverser.SelectedIndex>0) gui["Reverser"]=reverser.Text;
			}
		}
		private void StartConnection()
		{
			Guard(()=>{
				ReadSettings(); settings.Calibration.Validate();
				if(selected==null || settings.Calibration.Device!=selected.Identity || ports.Text=="") throw new InvalidOperationException("장치 캘리브레이션 및 COM 포트를 확인하세요.");
				Directory.CreateDirectory(Path.GetDirectoryName(path)); settings.Save(path);
				lock(gate) requested=true;
			});
		}
		private void Manual()
		{
			Guard(()=>{string frame=Protocol.Validate(manual.Text);lock(gate){if(!connected) throw new InvalidOperationException("먼저 연결하세요.");manualPending=frame;}});
		}
		private void Simulate()
		{
			Guard(()=>{
				var profile=CurrentProfile();
				profile.Validate();
				using(var dialog=new Form {Text="가상 입력 테스트",Size=new Size(450,270),StartPosition=FormStartPosition.CenterParent})
				{
					var power=Combo();
					var brake=Combo();
					power.Items.AddRange(Calibration.Power);
					brake.Items.AddRange(Calibration.Brake);
					power.SelectedIndex=0;
					brake.SelectedIndex=0;
					var panel=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,Padding=new Padding(10)};
					panel.Controls.Add(power);
					panel.Controls.Add(brake);
					panel.Controls.Add(Button("출력 확인 및 수동 메시지 생성",()=>{
						var value=profile.Convert(power.Text,brake.Text);
						manual.Text=Protocol.Frame(value.Item1,value.Item2,new Dictionary<string,string>());
						Append("가상 "+power.Text+" "+brake.Text+" → "+manual.Text);
						dialog.Close();
					}));
					panel.Controls.Add(Label("생성된 메시지는 디버그 탭의 전송 버튼으로 보낼 수 있습니다."));
					dialog.Controls.Add(panel);
					dialog.ShowDialog(this);
				}
			});
		}
		private void Append(string line)
		{
			if(log.TextLength>30000) log.Clear();
			string entry=DateTime.Now.ToString("HH:mm:ss.fff")+" "+line+Environment.NewLine;
			log.AppendText(entry);
			try
			{
				string directory=Path.GetDirectoryName(path);
				Directory.CreateDirectory(directory);
				string file=Path.Combine(directory,"events.log");
				if(File.Exists(file) && new FileInfo(file).Length>1024*1024)
				{
					string previous=Path.Combine(directory,"events.previous.log");
					if(File.Exists(previous))File.Delete(previous);
					File.Move(file,previous);
				}
				File.AppendAllText(file,entry);
				logFailure=null;
			}
			catch(Exception e)
			{
				if(logFailure!=e.Message)log.AppendText("로그 파일 오류: "+e.Message+Environment.NewLine);
				logFailure=e.Message;
			}
		}
		private string decoded="", converted="", pressed="";
		private void Render()
		{
			lock(gate)
			{
				bool busy=requested||connected;
				connect.Enabled=!busy; disconnect.Enabled=busy; devices.Enabled=ports.Enabled=profiles.Enabled=scan.Enabled=!busy; settingsPage.Enabled=!busy;
				status.Text=(connected?"시리얼 연결":requested?"연결 시도 중":"시리얼 연결 대기")+" / "+(latest==null?"입력 없음 "+inputError:"입력 연결");
				physical.Text=decoded; output.Text=converted; buttonStatus.Text=pressed; syncP0.Enabled=latest!=null;
				raw.Text=latest==null?inputError:latest.ToString();
				if(workerEvent!=observedStatus){Append(workerEvent);observedStatus=workerEvent;}
				string record=(latest==null?inputError:latest.ToString())+" | "+decoded+" | "+lastFrame;
				if(record!=lastLogged){Append(record);lastLogged=record;}
			}
		}
		private void Worker()
		{
			IOutput serial=null;
			Engine engine=null;
			Calibration activeCalibration=null;
			Profile activeProfile=null;
			int activeDelay=-1;
			long nextSend=0,retry=0;
			Joystick active=null;
			try
			{
				while(!closing)
				{
					Joystick device;
					bool want;
					Settings config;
					Calibration calibration;
					Profile profile;
					Dictionary<string,string> switches;
					ulong? sync;
					lock(gate)
					{
						device=selected;want=requested;config=settings;calibration=config.Calibration;
						profile=config.Profiles.FirstOrDefault(x=>x.Name==config.ProfileName);
						switches=new Dictionary<string,string>(gui);
						sync=syncPattern;syncPattern=null;
					}
					if(device!=active)
					{
						if(active!=null) active.Dispose();
						active=device;engine=null;activeCalibration=null;
					}
					Snapshot state=null;
					try
					{
						if(device!=null) state=device.Read();
						lock(gate)
						{
							if(selected==device)
							{
								if(state==null || latest==null || latestPattern!=state.Pattern) stableSince=clock.ElapsedMilliseconds;
								latest=state;latestDevice=device;
								if(state!=null) latestPattern=state.Pattern;
								inputError="";
							}
						}
					}
					catch(Exception e)
					{
						engine=null;activeCalibration=null;
						lock(gate){latest=null;inputError=e.Message;}
					}
					try
					{
						if(state!=null && calibration.Device==device.Identity && profile!=null)
						{
							if(engine==null || activeCalibration!=calibration || activeProfile!=profile || activeDelay!=config.Filter)
							{
								try
								{
									engine=new Engine(calibration,profile,config.Filter);
									activeCalibration=calibration;activeProfile=profile;activeDelay=config.Filter;
								}
								catch(InvalidOperationException){engine=null;}
							}
							if(engine!=null)
							{
								if(sync.HasValue)
								{
									try
									{
										if(sync.Value!=state.Pattern) throw new InvalidOperationException("동기화 중 입력이 변경되었습니다.");
										engine.SynchronizeP0(state,clock.ElapsedMilliseconds);
										lock(gate)workerEvent="P0 동기화 완료";
									}
									catch(InvalidOperationException e){lock(gate)workerEvent=e.Message;}
								}
								engine.Update(state,clock.ElapsedMilliseconds);
								lock(gate)
								{
									decoded=(engine.Power??(engine.NeedsPowerSync?"P0/P4 동기화 필요":"역행 판별 대기"))+" / "+(engine.Brake??"잘못된 입력");
									converted=engine.Output==null?"안정화 또는 동기화 대기":engine.Output.Item1+" / "+engine.Output.Item2;
									pressed=String.Join(" ",Calibration.Buttons.Where(x=>calibration.Pressed(state.Pattern,x)));
								}
							}
						}
						if(state==null || engine==null)
						{
							lock(gate){decoded="—";converted="—";pressed="—";}
						}
						if(!want || state==null || engine==null)
						{
							if(serial!=null)
							{
								try
								{
									if(config.SendOnDisconnect) serial.Write(Protocol.Frame(config.DisconnectPower,config.DisconnectBrake,new Dictionary<string,string>()));
								}
								finally {serial.Dispose();serial=null;}
							}
							lock(gate){if(connected)workerEvent=state==null?"입력 연결 해제":"시리얼 연결 해제";connected=false;if(want&&!config.Reconnect)requested=false;}
						}
						else
						{
							if(serial==null && clock.ElapsedMilliseconds>=retry)
							{
								serial=new SerialOutput(config.Port);
								engine.DiscardPendingPulses();
								nextSend=0;
								lock(gate){connected=true;workerEvent="시리얼 연결: "+config.Port;}
							}
							if(serial!=null && clock.ElapsedMilliseconds>=nextSend)
							{
								string manualFrame;
								lock(gate){manualFrame=manualPending;manualPending=null;}
								var frame=manualFrame??engine.Frame(switches);
								if(frame!=null){serial.Write(frame);lock(gate)lastFrame=frame;}
								nextSend=clock.ElapsedMilliseconds+config.Interval;
							}
						}
					}
					catch(Exception e)
					{
						if(serial!=null){try{serial.Dispose();}catch{}}
						serial=null;retry=clock.ElapsedMilliseconds+1000;
						lock(gate){connected=false;workerEvent=e.Message;if(!config.Reconnect)requested=false;}
					}
					if(state==null) Thread.Sleep(100);
				}
			}
			finally
			{
				if(active!=null)active.Dispose();
				if(serial!=null)
				{
					try{if(settings.SendOnDisconnect)serial.Write(Protocol.Frame(settings.DisconnectPower,settings.DisconnectBrake,new Dictionary<string,string>()));}catch{}
					serial.Dispose();
				}
			}
		}
	}
}

