using System;
using System.IO;
using System.Linq;
using HIDMaestro;

namespace MetroBridge.Jrets
{
    internal static class ButtonMappingTests
    {
        private static void Check(bool result, string description)
        {
            if (!result) throw new InvalidOperationException("FAIL JRETS button mapping: " + description);
        }

        public static void Run()
        {
            var calibration = Calibration.MeasuredHid("test");
            var mapping = new ButtonMapping();
            var actions = Enum.GetValues<JretsAction>();
            for (int i = 0; i < Calibration.Buttons.Length; i++)
            {
                string name = Calibration.Buttons[i];
                var physical = (PhysicalButton)(1 << i);
                Check(ButtonMapping.Read(calibration, calibration.Samples[name]) == physical, "physical " + name);
                foreach (var action in actions)
                {
                    mapping[name] = action;
                    var gesture = new SyncGesture();
                    var mapped = new MappedButtons(mapping);
                    gesture.Update(physical, true, 0);
                    mapped.Update(physical, gesture, true);
                    var first = mapped.Held | mapped.Pulse;
                    gesture.Update(physical, true, 200);
                    mapped.Update(physical, gesture, true);
                    Check((first | mapped.Held | mapped.Pulse) == action, name + " -> " + action);
                    gesture.Update(physical, true, 400);
                    mapped.Update(physical, gesture, true);
                    bool horn = action == JretsAction.ElectronicHorn || action == JretsAction.AirHorn;
                    Check(mapped.Pulse == JretsAction.None && mapped.Held == (horn ? action : JretsAction.None), "hold " + name + " -> " + action);
                    gesture.Update(PhysicalButton.None, true, 410);
                    mapped.Update(PhysicalButton.None, gesture, true);
                    Check((mapped.Held | mapped.Pulse) == JretsAction.None, "release " + name);
                }
                mapping[name] = JretsAction.None;
            }
            mapping["A"] = JretsAction.ElectronicHorn;
            mapping["B"] = JretsAction.AirHorn;
            mapping["C"] = JretsAction.EbReset;
            mapping["SELECT"] = JretsAction.AtsConfirm;
            mapping["START"] = JretsAction.CruiseControl;
            var sync = new SyncGesture();
            var buttons = new MappedButtons(mapping);
            const PhysicalButton chord = PhysicalButton.Select | PhysicalButton.Start;
            Check(!sync.Update(PhysicalButton.Select, true, 0) && sync.Active == PhysicalButton.None, "chord arbitration");
            Check(!sync.Update(chord, true, 80) && sync.BlocksOutput, "chord start");
            Check(sync.Update(chord, true, 1080), "chord toggle");
            Check(!sync.Update(chord, true, 1500), "chord toggles once");
            Check(!sync.Update(PhysicalButton.Start, true, 1510) && sync.BlocksOutput && sync.Active == PhysicalButton.None, "release skew");
            Check(!sync.Update(PhysicalButton.None, true, 1520) && !sync.BlocksOutput && sync.Tap == PhysicalButton.None, "chord release");
            sync.Update(PhysicalButton.Select, true, 1600);
            buttons.Update(PhysicalButton.Select, sync, true);
            sync.Update(PhysicalButton.None, true, 1700);
            buttons.Update(PhysicalButton.None, sync, true);
            Check(buttons.Pulse == JretsAction.AtsConfirm, "short SELECT tap");
            sync.Update(PhysicalButton.Start, true, 1800);
            buttons.Update(PhysicalButton.Start, sync, true);
            sync.Update(PhysicalButton.None, true, 1850);
            buttons.Update(PhysicalButton.None, sync, true);
            Check(buttons.Pulse == JretsAction.CruiseControl, "short START tap");
            var combined = PhysicalButton.A | PhysicalButton.C;
            sync.Update(combined, true, 1860);
            buttons.Update(combined, sync, true);
            Check(buttons.Held == JretsAction.ElectronicHorn && buttons.Pulse == JretsAction.EbReset, "simultaneous buttons");
            buttons.Update(combined, sync, true);
            Check(buttons.Held == JretsAction.ElectronicHorn && buttons.Pulse == JretsAction.None, "no repeated pulse");
            buttons.Update(combined, sync, false);
            buttons.Update(combined, sync, true);
            Check((buttons.Held | buttons.Pulse) == JretsAction.None, "invalidation and no stale presses");
            buttons.Update(PhysicalButton.None, sync, true);
            buttons.Update(combined, sync, true);
            Check(buttons.Held == JretsAction.ElectronicHorn && buttons.Pulse == JretsAction.EbReset, "press again after invalidation");
            sync.Update(chord, false, 2000);
            Check(!sync.Update(chord, true, 2100) && !sync.Update(chord, true, 3300), "no focus-restored chord");
            sync.Update(PhysicalButton.None, true, 3310);

            string settings = Path.Combine(Path.GetTempPath(), "jrets-buttons-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                mapping.Save(settings);
                var loaded = ButtonMapping.Load(settings);
                Check(Calibration.Buttons.All(name => mapping[name] == loaded[name]), "settings round trip");
                loaded["A"] = JretsAction.AlarmContinuation;
                loaded.Save(settings);
                Check(ButtonMapping.Load(settings)["A"] == JretsAction.AlarmContinuation, "settings overwrite");
            }
            finally { if (File.Exists(settings)) File.Delete(settings); }

            using var context = new HMContext(HMBackend.Usbip);
            context.LoadDefaultProfiles();
            var profile = context.GetProfile("xbox-360-wired");
            var neutral = XboxOutput.Compose(profile, NotchCommand.None, JretsAction.None);
            var electronic = XboxOutput.Compose(profile, NotchCommand.PowerUp, JretsAction.ElectronicHorn);
            var all = XboxOutput.Compose(profile, NotchCommand.BrakeDown,
                JretsAction.ElectronicHorn | JretsAction.AirHorn | JretsAction.EbReset | JretsAction.AtsConfirm | JretsAction.AlarmContinuation | JretsAction.CruiseControl);
            Check(electronic.Hat == HMHat.South && electronic.Buttons == HMButton.None, "horn with power");
            Check(all.Buttons == (HMButton.X | HMButton.LeftBumper | HMButton.RightBumper | HMButton.B), "buttons with brake release");
            Check(electronic.Axes.SequenceEqual(HMGamepadStateHelpers.StandardAxes(profile, leftTrigger: 0.5f)), "half left trigger");
            Check(all.Axes.SequenceEqual(HMGamepadStateHelpers.StandardAxes(profile, leftTrigger: 1f, rightTrigger: 1f)), "full triggers");
            Check(neutral.Buttons == HMButton.None && neutral.Hat == HMHat.None, "neutral output");
            Console.WriteLine("PASS 35 button assignments, held/pulse output, chord and short taps, combined Xbox state, settings persistence");
        }
    }
}
