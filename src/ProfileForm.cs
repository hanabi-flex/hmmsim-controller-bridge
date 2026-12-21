using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MetroBridge
{
	public class ProfileForm : Form
	{
		private readonly TextBox name=new TextBox {Width=360};
		private readonly CheckBox single=new CheckBox {Text="원핸들 (제동 우선)",AutoSize=true}, fractional=new CheckBox {Text="소수점 허용 (실기 확인 후 사용)",AutoSize=true};
		private readonly DataGridView notches=new DataGridView {Height=260,Width=700,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false};
		private readonly DataGridView buttons=new DataGridView {Height=175,Width=700,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false};
		private readonly Profile profile;
		private bool updatingButtons;
		private sealed class Choice
		{
			public string Value { get; set; }
			public string Label { get; set; }
		}
		private static readonly Dictionary<string,string> FunctionNames=new Dictionary<string,string>
		{
			{"","미할당"},{"ADS","교직절환"},{"ELBCOS","회생제동차단"},{"HLpS","전조등"},
			{"HLpDS","전조등 반감"},{"TLS","시간표등"},{"BzS3","승무원 연락부저"},{"PanDS","판타 하강"},
			{"PanUS","판타 상승"},{"MCBCS","MCB 투입"},{"MCBOS","MCB 차단"},{"EPanDS","비상 판타 하강"},
			{"ACMCS","보조공기압축기"},{"PBS","주차제동"},{"15KS","15km/h"},{"ASOS","특수운전"},
			{"Klaxon","경적"},{"WWS","창닦이"},{"DHS","출입문 반감"},{"DOSL","왼쪽 출입문 열림"},
			{"DCSL","왼쪽 출입문 닫힘"},{"DROSL","왼쪽 출입문 재개폐"},{"DoorKeyL","왼쪽 출입문 키"},
			{"DOSR","오른쪽 출입문 열림"},{"DCSR","오른쪽 출입문 닫힘"},{"DROSR","오른쪽 출입문 재개폐"},
			{"DoorKeyR","오른쪽 출입문 키"},{"DSD","DSD"},{"Reverser","역전기"}
		};
		private static DataGridViewComboBoxColumn ChoiceColumn(string header, int width, Choice[] values)
		{
			return new DataGridViewComboBoxColumn {HeaderText=header,Width=width,DataSource=values,
				DisplayMember="Label",ValueMember="Value",DisplayStyle=DataGridViewComboBoxDisplayStyle.DropDownButton};
		}
		public static bool Edit(Profile profile) {using(var form=new ProfileForm(profile))return form.ShowDialog()==DialogResult.OK;}
		private ProfileForm(Profile p)
		{
			profile=p;
			Text="차량 프로필 편집"; Size=new Size(780,680); StartPosition=FormStartPosition.CenterParent;
			Font=new Font("맑은 고딕",9);
			var panel=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(12)};
			Controls.Add(panel);
			name.Text=p.Name; single.Checked=p.Single;fractional.Checked=p.Fractional;
			panel.Controls.Add(new Label {Text="프로필 이름",AutoSize=true}); panel.Controls.Add(name);
			panel.Controls.Add(single);panel.Controls.Add(fractional);
			notches.Columns.Add("Notch","물리 노치");notches.Columns.Add("Output","출력값");
			notches.Columns[0].ReadOnly=true;
			for(int i=0;i<p.Power.Length;i++)notches.Rows.Add(Calibration.Power[i],p.Power[i]);
			for(int i=0;i<p.Brake.Length;i++)notches.Rows.Add(Calibration.Brake[i],p.Brake[i]);
			panel.Controls.Add(notches);
			panel.Controls.Add(new Label {Text="버튼 기능과 동작을 선택하고 활성/비활성 값을 지정하세요.",AutoSize=true});
			buttons.Columns.Add("Button","물리 버튼");
			buttons.Columns[0].ReadOnly=true;
			buttons.Columns[0].Width=85;
			var keys=new[]{""}.Concat(Protocol.Switches.Keys.OrderBy(x=>FunctionNames.ContainsKey(x)?FunctionNames[x]:x));
			buttons.Columns.Add(ChoiceColumn("기능",230,keys.Select(x=>new Choice {Value=x,Label=FunctionNames.ContainsKey(x)?FunctionNames[x]+(x==""?"":" ("+x+")"):x}).ToArray()));
			buttons.Columns.Add(ChoiceColumn("동작",125,new[]{
				new Choice {Value="Hold",Label="누르는 동안"},
				new Choice {Value="Toggle",Label="토글"},
				new Choice {Value="Pulse",Label="단발"}
			}));
			buttons.Columns.Add(new DataGridViewComboBoxColumn {HeaderText="활성 값",Width=105});
			buttons.Columns.Add(new DataGridViewComboBoxColumn {HeaderText="비활성 값",Width=105});
			for(int index=0;index<Calibration.Buttons.Length;index++)
			{
				string label=Calibration.Buttons[index];
				Mapping mapping=p.Mappings[label];
				int row=buttons.Rows.Add(label,mapping.Key,mapping.Mode);
				ConfigureValues(buttons.Rows[row],mapping.Active,mapping.Inactive);
			}
			buttons.CurrentCellDirtyStateChanged+=(sender,e)=>{
				if(buttons.IsCurrentCellDirty && buttons.CurrentCell is DataGridViewComboBoxCell)
					buttons.CommitEdit(DataGridViewDataErrorContexts.Commit);
			};
			buttons.CellValueChanged+=(sender,e)=>{
				if(!updatingButtons && e.RowIndex>=0 && e.ColumnIndex==1)
					ConfigureValues(buttons.Rows[e.RowIndex],null,null);
			};
			panel.Controls.Add(buttons);
			var save=new Button {Text="적용",AutoSize=true};save.Click+=(s,e)=>Apply();panel.Controls.Add(save);
		}
		private void ConfigureValues(DataGridViewRow row,string active,string inactive)
		{
			string key=Convert.ToString(row.Cells[1].Value);
			string[] values=key=="" ? new[]{"On","Off"} : Protocol.Switches[key];
			if(!values.Contains(active)) active=key=="WWS"?"1":values[0];
			if(!values.Contains(inactive) || inactive==active)
				inactive=values.Contains("Off") && active!="Off" ? "Off" : values.First(x=>x!=active);
			updatingButtons=true;
			try
			{
				var activeCell=(DataGridViewComboBoxCell)row.Cells[3];
				var inactiveCell=(DataGridViewComboBoxCell)row.Cells[4];
				activeCell.Value=null;
				inactiveCell.Value=null;
				activeCell.Items.Clear();
				inactiveCell.Items.Clear();
				activeCell.Items.AddRange(values);
				inactiveCell.Items.AddRange(values);
				activeCell.Value=active;
				inactiveCell.Value=inactive;
			}
			finally{updatingButtons=false;}
		}
		private void Apply()
		{
			try
			{
				notches.EndEdit(); buttons.EndEdit();
				profile.Name=name.Text.Trim();profile.Single=single.Checked;profile.Fractional=fractional.Checked;
				for(int i=0;i<6;i++)profile.Power[i]=Decimal.Parse(Convert.ToString(notches.Rows[i].Cells[1].Value));
				for(int i=0;i<10;i++)profile.Brake[i]=Int32.Parse(Convert.ToString(notches.Rows[i+6].Cells[1].Value));
				foreach(DataGridViewRow row in buttons.Rows)
				{
					var m=profile.Mappings[Convert.ToString(row.Cells[0].Value)];
					m.Key=Convert.ToString(row.Cells[1].Value);m.Mode=Convert.ToString(row.Cells[2].Value);
					m.Active=Convert.ToString(row.Cells[3].Value);m.Inactive=Convert.ToString(row.Cells[4].Value);
				}
				profile.Validate(); DialogResult=DialogResult.OK;Close();
			}
			catch(Exception e){MessageBox.Show(e.Message,"프로필 오류");}
		}
	}
	internal static class Program
	{
		[STAThread] public static void Main(string[] args)
		{
			Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
			if(args.Length==1 && args[0]=="--smoke")
			{
				using(var form=new MainForm(true)) { form.Opacity=0; form.Shown+=(s,e)=>form.BeginInvoke(new Action(form.Close)); Application.Run(form); }
				return;
			}
			Application.Run(new MainForm());
		}
	}
}




