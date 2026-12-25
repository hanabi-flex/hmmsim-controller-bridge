using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using HIDMaestro;

namespace MetroBridge.Jrets
{
    [Flags]
    internal enum PhysicalButton { None = 0, A = 1, B = 2, C = 4, Select = 8, Start = 16 }

    [Flags]
    internal enum JretsAction
    {
        None = 0, ElectronicHorn = 1, AirHorn = 2, EbReset = 4,
        AtsConfirm = 8, AlarmContinuation = 16, CruiseControl = 32
    }

    internal sealed class ButtonMapping
    {
        public static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "MetroBridge", "jrets-buttons.json");
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        };
        private readonly Dictionary<string, JretsAction> mappings = Calibration.Buttons.ToDictionary(name => name, _ => JretsAction.None);

        public JretsAction this[string name]
        {
            get => mappings[name];
            set
            {
                if (!mappings.ContainsKey(name) || !Enum.IsDefined(value)) throw new ArgumentException("Invalid button mapping");
                mappings[name] = value;
            }
        }

        public static string Label(JretsAction action) => action switch
        {
            JretsAction.None => "지정 안 함",
            JretsAction.ElectronicHorn => "전자경적",
            JretsAction.AirHorn => "공기경적",
            JretsAction.EbReset => "EB 리셋",
            JretsAction.AtsConfirm => "ATS 확인",
            JretsAction.AlarmContinuation => "경보지속",
            JretsAction.CruiseControl => "정속주행 / 배기 브레이크(억속 2)",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        public static ButtonMapping Load(string path)
        {
            var result = new ButtonMapping();
            if (!File.Exists(path)) return result;
            var data = JsonSerializer.Deserialize<Dictionary<string, JretsAction>>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("버튼 설정 파일이 비어 있습니다.");
            foreach (var pair in data) result[pair.Key] = pair.Value;
            return result;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(mappings, JsonOptions));
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static PhysicalButton Read(Calibration calibration, ulong pattern)
        {
            var result = PhysicalButton.None;
            for (int i = 0; i < Calibration.Buttons.Length; i++)
                if (calibration.Pressed(pattern, Calibration.Buttons[i])) result |= (PhysicalButton)(1 << i);
            return result;
        }

        public JretsAction Resolve(PhysicalButton physical)
        {
            var result = JretsAction.None;
            for (int i = 0; i < Calibration.Buttons.Length; i++)
                if ((physical & (PhysicalButton)(1 << i)) != 0) result |= this[Calibration.Buttons[i]];
            return result;
        }
    }

    internal sealed class MappedButtons
    {
        private const JretsAction Horns = JretsAction.ElectronicHorn | JretsAction.AirHorn;
        private const PhysicalButton Ordinary = PhysicalButton.A | PhysicalButton.B | PhysicalButton.C;
        private readonly ButtonMapping mapping;
        private PhysicalButton blocked;
        private JretsAction previous;
        public JretsAction Held { get; private set; }
        public JretsAction Pulse { get; private set; }

        public MappedButtons(ButtonMapping mapping) { this.mapping = mapping; }

        public void Update(PhysicalButton raw, SyncGesture gesture, bool enabled)
        {
            var blockedBeforeRelease = blocked;
            blocked &= raw;
            if (!enabled)
            {
                // Do not replay a button pressed before synchronization or during focus loss.
                blocked |= raw;
                previous = Held = Pulse = JretsAction.None;
                return;
            }
            var active = mapping.Resolve(((raw & Ordinary) | gesture.Active) & ~blocked);
            var tapped = mapping.Resolve(gesture.Tap & ~blockedBeforeRelease);
            Held = active & Horns;
            Pulse = ((active & ~previous) & ~Horns) | (tapped & ~active);
            previous = active;
        }
    }

    internal static class XboxOutput
    {
        public static HMGamepadState Compose(HMProfile profile, NotchCommand command, JretsAction actions)
        {
            var buttons = HMButton.None;
            var hat = HMHat.None;
            switch (command)
            {
                case NotchCommand.PowerUp: hat = HMHat.South; break;
                case NotchCommand.PowerDown: hat = HMHat.North; break;
                case NotchCommand.BrakeEmergency: hat = HMHat.East; break;
                case NotchCommand.BrakeUp: buttons = HMButton.A; break;
                case NotchCommand.BrakeDown: buttons = HMButton.X; break;
            }
            if ((actions & JretsAction.AtsConfirm) != 0) buttons |= HMButton.LeftBumper;
            if ((actions & JretsAction.AlarmContinuation) != 0) buttons |= HMButton.RightBumper;
            if ((actions & JretsAction.CruiseControl) != 0) buttons |= HMButton.B;
            // Xbox360 Basic maps LT soft pull to Horn1 and full pull to Horn2.
            float lt = (actions & JretsAction.AirHorn) != 0 ? 1f : (actions & JretsAction.ElectronicHorn) != 0 ? 0.5f : 0f;
            float rt = (actions & JretsAction.EbReset) != 0 ? 1f : 0f;
            return new HMGamepadState {
                Axes = HMGamepadStateHelpers.StandardAxes(profile, leftTrigger: lt, rightTrigger: rt),
                Buttons = buttons, Hat = hat
            };
        }
    }
}
