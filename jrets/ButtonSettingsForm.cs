using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MetroBridge.Jrets
{
    internal sealed class ButtonSettingsForm : Form
    {
        private readonly ButtonMapping mapping;
        private readonly ComboBox[] choices = new ComboBox[Calibration.Buttons.Length];
        private readonly JretsAction[] actions = Enum.GetValues<JretsAction>();

        public ButtonSettingsForm(ButtonMapping mapping)
        {
            this.mapping = mapping;
            Text = "JRETS 버튼 매핑";
            Font = new Font("맑은 고딕", 10f);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(490, 345);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, RowCount = 8 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var intro = new Label { Text = "각 버튼에 연결할 JRETS 운전 기능을 선택하세요.", AutoSize = true, Anchor = AnchorStyles.Left };
            table.Controls.Add(intro, 0, 0);
            table.SetColumnSpan(intro, 2);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            for (int i = 0; i < choices.Length; i++)
            {
                string name = Calibration.Buttons[i];
                var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
                combo.Items.AddRange(actions.Select(action => (object)ButtonMapping.Label(action)).ToArray());
                combo.SelectedIndex = Array.IndexOf(actions, mapping[name]);
                choices[i] = combo;
                table.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left }, 0, i + 1);
                table.Controls.Add(combo, 1, i + 1);
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            }
            var notice = new Label {
                Text = "경적은 누르는 동안, 나머지는 한 번씩 입력됩니다.\nSELECT+START를 함께 1초 누르면 동기화 또는 중단합니다.",
                AutoSize = true, Anchor = AnchorStyles.Left
            };
            table.Controls.Add(notice, 0, 6);
            table.SetColumnSpan(notice, 2);
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var save = new Button { Text = "저장", AutoSize = true };
            save.Click += Save;
            var cancel = new Button { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            table.Controls.Add(buttons, 0, 7);
            table.SetColumnSpan(buttons, 2);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            Controls.Add(table);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void Save(object sender, EventArgs e)
        {
            try
            {
                for (int i = 0; i < choices.Length; i++) mapping[Calibration.Buttons[i]] = actions[choices[i].SelectedIndex];
                mapping.Save(ButtonMapping.SettingsPath);
                DialogResult = DialogResult.OK;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "버튼 설정 저장 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static bool Configure(ButtonMapping mapping)
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            using var form = new ButtonSettingsForm(mapping);
            return form.ShowDialog() == DialogResult.OK;
        }
    }
}
