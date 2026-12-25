using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using HIDMaestro;

namespace MetroBridge.Jrets
{
    internal static class Program
    {
        private const int PressMs = 40;
        private const int ReleaseMs = 100;
        private static volatile bool stopping;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private static bool GameForeground()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint processId);
            if (processId == 0) return false;
            try
            {
                using (var process = Process.GetProcessById((int)processId))
                    return process.ProcessName.Equals("JREAST_TrainSimulator", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
        }

        private static void Send(HMController pad, NotchCommand command, JretsAction actions = JretsAction.None)
        {
            pad.SubmitState(XboxOutput.Compose(pad.Profile, command, actions));
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.CancelKeyPress += (sender, eventArgs) => { eventArgs.Cancel = true; stopping = true; };
            try
            {
                if (args.SequenceEqual(new[] { "--self-test" })) return SelfTest();
                bool configure = args.SequenceEqual(new[] { "--configure" });
                bool run = args.Length == 0;
                var mapping = run || configure ? ButtonMapping.Load(ButtonMapping.SettingsPath) : null;
                if (configure || (run && !File.Exists(ButtonMapping.SettingsPath)))
                {
                    if (!ButtonSettingsForm.Configure(mapping) || configure) return 0;
                }
                if (!HMContext.IsUsbipBackendAvailable)
                    throw new InvalidOperationException("USB/IP 호스트 드라이버가 필요합니다. SerialLoom에서 설치한 USB/IP 드라이버를 확인하세요.");
                using (var context = new HMContext(HMBackend.Usbip))
                {
                    context.LoadDefaultProfiles();
                    using (var pad = context.CreateController(context.GetProfile("xbox-360-wired"), "metrobridge-jrets-211", HMBackend.Usbip))
                    {
                        Send(pad, NotchCommand.None);
                        Console.WriteLine("가상 Xbox 360 컨트롤러 생성 완료. Steam Input의 Xbox360 Basic 공식 레이아웃을 적용하세요.");
                        try
                        {
                            if (args.Length == 2 && args[0] == "--diagnostic") Diagnostic(pad, args[1]);
                            else if (run) Run(pad, mapping);
                            else throw new ArgumentException("사용법: Jrets211Bridge [--configure | --self-test | --diagnostic command-file]");
                        }
                        finally { Send(pad, NotchCommand.None); }
                    }
                }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }

        private static void Run(HMController pad, ButtonMapping mapping)
        {
            Console.WriteLine("211계 실험 모드 (P0~P5, N/HB/B1~B7/EB). Ctrl+C로 종료합니다.");
            Console.WriteLine("물리 제동 B0=N, B1=HB, B2~B8=게임 B1~B7, EB=EB.");
            Console.WriteLine("운전 화면에서 물리·게임 P0 및 대응하는 제동 위치를 확인하고 SELECT+START를 1초간 누르면 동기화합니다.");
            Console.WriteLine("송신 중 SELECT+START를 함께 1초간 누르면 동기화를 해제합니다. 두 버튼을 떼고 다시 동기화할 수 있습니다.");
            Console.WriteLine("버튼 매핑: " + string.Join(", ", Calibration.Buttons.Select(name => name + "=" + ButtonMapping.Label(mapping[name]))));
            Console.WriteLine("매핑 변경: Jrets211Bridge.exe --configure 실행 후 브리지를 다시 시작하세요.");
            var controller = new NotchController();
            var clock = Stopwatch.StartNew();
            while (!stopping)
            {
                var devices = Joystick.Discover();
                if (devices.Count != 1)
                {
                    Console.WriteLine("지원 HID 장치 1대를 연결하세요. 검색 중...");
                    Thread.Sleep(1000);
                    continue;
                }
                using (var device = devices[0])
                {
                    var calibration = Calibration.MeasuredHid(device.Identity);
                    var engine = new Engine(calibration, new Profile(), 50);
                    long next = 0;
                    var gesture = new SyncGesture();
                    var mapped = new MappedButtons(mapping);
                    JretsAction lastHeld = JretsAction.None;
                    string previousPhysical = null;
                    try
                    {
                        while (!stopping)
                        {
                            var snapshot = device.Read();
                            long now = clock.ElapsedMilliseconds;
                            engine.Update(snapshot, now);
                            bool foreground = GameForeground();
                            var physicalButtons = ButtonMapping.Read(calibration, snapshot.Pattern);
                            bool toggle = gesture.Update(physicalButtons, foreground, now);
                            bool disarm = toggle && controller.Synchronized;
                            string reason = !foreground ? "게임 포커스 상실" : disarm ? "SELECT+START 입력" : !engine.Valid ? "HID 위치 판별 불가" : null;
                            if (reason != null && controller.Synchronized)
                            {
                                Console.WriteLine("동기화 해제: " + reason);
                                controller.Invalidate();
                            }
                            if (toggle && !disarm)
                            {
                                controller.Invalidate();
                                if (engine.RawPower == "P0/P4" && engine.Brake == engine.StableBrake && Array.IndexOf(Calibration.Brake, engine.StableBrake) >= 0)
                                {
                                    engine.SynchronizeP0(snapshot, now);
                                    controller.Synchronize(NotchController.MapBrake(Array.IndexOf(Calibration.Brake, engine.StableBrake)));
                                    next = now + ReleaseMs;
                                    Console.WriteLine("동기화: P0 / " + BrakeName(controller.Brake));
                                }
                                else Console.WriteLine("동기화 실패: 실제 P0 및 정규 제동 위치에 놓으세요.");
                            }
                            if (engine.Valid)
                            {
                                string physical = engine.StablePower + " / " + engine.StableBrake;
                                if (physical != previousPhysical)
                                {
                                    Console.WriteLine("물리 입력: " + physical);
                                    previousPhysical = physical;
                                }
                            }
                            bool enabled = foreground && controller.Synchronized && engine.Valid && !gesture.BlocksOutput;
                            mapped.Update(physicalButtons, gesture, enabled);
                            if (mapped.Held != lastHeld)
                            {
                                Send(pad, NotchCommand.None, mapped.Held);
                                Console.WriteLine(mapped.Held == JretsAction.None ? "경적 해제" : "경적 유지: " + mapped.Held);
                                lastHeld = mapped.Held;
                            }
                            if (!enabled) continue;
                            Advance(pad, controller, Array.IndexOf(Calibration.Power, engine.StablePower), NotchController.MapBrake(engine.Output.Item2), clock, ref next, mapped.Held, mapped.Pulse);
                            if (!controller.Synchronized && lastHeld != JretsAction.None)
                            {
                                Send(pad, NotchCommand.None);
                                lastHeld = JretsAction.None;
                            }
                        }
                    }
                    catch (IOException e) { Console.WriteLine("HID 연결 해제: " + e.Message); }
                    finally { controller.Invalidate(); Send(pad, NotchCommand.None); }
                }
                if (!stopping) Thread.Sleep(500);
            }
        }

        private static string BrakeName(int brake)
        {
            if (brake == NotchController.EmergencyBrake) return "EB";
            if (brake == NotchController.HoldingBrake) return "HB";
            return brake == 0 ? "B0" : "B" + (brake - 1);
        }

        private static void Advance(HMController pad, NotchController controller, int power, int brake, Stopwatch clock, ref long next,
            JretsAction held = JretsAction.None, JretsAction pulse = JretsAction.None)
        {
            var command = clock.ElapsedMilliseconds < next ? NotchCommand.None : controller.Next(power, brake);
            if (command == NotchCommand.None && pulse == JretsAction.None) return;
            Send(pad, command, held | pulse);
            // Finish a short pulse before another HID read, which can block on disconnect.
            bool foregroundAfterPulse = false;
            try { Thread.Sleep(PressMs); }
            finally
            {
                foregroundAfterPulse = !stopping && GameForeground();
                Send(pad, NotchCommand.None, foregroundAfterPulse ? held : JretsAction.None);
            }
            if (!foregroundAfterPulse) { controller.Invalidate(); return; }
            if (pulse != JretsAction.None) Console.WriteLine("버튼 입력: " + pulse);
            if (command == NotchCommand.None) return;
            controller.Sent(command);
            next = clock.ElapsedMilliseconds + ReleaseMs;
            Console.WriteLine(command + " → P" + controller.Power + " / " + BrakeName(controller.Brake));
        }

        // For virtual-input tests only. The command file contains "sync 4",
        // "2 4", or "stop". Brake numbers include HB: 0=N, 1=HB, 2=B1, ..., 9=EB.
        private static void Diagnostic(HMController pad, string path)
        {
            var controller = new NotchController();
            var clock = Stopwatch.StartNew();
            long next = 0;
            int power = 0, brake = 0;
            string previous = "";
            while (!stopping)
            {
                string command;
                try
                {
                    using (var input = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                        command = input.ReadToEnd().Trim();
                }
                catch (IOException) { Thread.Sleep(10); continue; }
                if (command.Length == 0) { Thread.Sleep(10); continue; }
                if (command == "stop") break;
                if (!GameForeground())
                {
                    controller.Invalidate(); previous = "";
                    Thread.Sleep(30); continue;
                }
                if (command != previous)
                {
                    var fields = command.Split(' ');
                    if (fields.Length == 2 && fields[0] == "sync" && int.TryParse(fields[1], out brake))
                    {
                        Send(pad, NotchCommand.None); power = 0;
                        controller.Synchronize(brake); next = clock.ElapsedMilliseconds + ReleaseMs;
                        Console.WriteLine("SYNC B" + brake);
                    }
                    else if (fields.Length == 2 && int.TryParse(fields[0], out power) && int.TryParse(fields[1], out brake))
                    {
                        if (power < 0 || power > NotchController.MaximumPower || brake < 0 || brake > NotchController.EmergencyBrake)
                            throw new ArgumentException("Invalid diagnostic target");
                        Console.WriteLine("TARGET P" + power + " " + BrakeName(brake));
                    }
                    else throw new ArgumentException("Invalid diagnostic command");
                    previous = command;
                }
                Advance(pad, controller, power, brake, clock, ref next);
                Thread.Sleep(10);
            }
        }

        private static int SelfTest()
        {
            ButtonMappingTests.Run();
            var calibration = Calibration.MeasuredHid("test");
            var engine = new Engine(calibration, new Profile(), 0);
            var neutral = Snapshot.FromHid(BitConverter.GetBytes(calibration.Samples["P0"]));
            engine.SynchronizeP0(neutral, 0);
            for (int p = 0; p < Calibration.Power.Length; p++)
            {
                var sample = Snapshot.FromHid(BitConverter.GetBytes(calibration.Samples[Calibration.Power[p]]));
                engine.Update(sample, p * 20);
                engine.Update(sample, p * 20 + 10);
                if (!engine.Valid || Array.IndexOf(Calibration.Power, engine.StablePower) != p) return 1;
            }
            var model = new NotchController();
            if (model.Next(4, 8) != NotchCommand.None) return 1;
            for (int initial = 0; initial <= NotchController.EmergencyBrake; initial++)
            for (int power = 0; power <= NotchController.MaximumPower; power++)
            for (int brake = 0; brake <= NotchController.EmergencyBrake; brake++)
            {
                model.Synchronize(initial);
                for (int step = 0; step < 20; step++)
                {
                    var command = model.Next(power, brake);
                    if (command == NotchCommand.None) break;
                    model.Sent(command);
                }
                if (model.Power != (brake == NotchController.EmergencyBrake ? 0 : power) || model.Brake != brake) return 1;
                model.Invalidate();
                if (model.Next(0, 0) != NotchCommand.None) return 1;
            }
            engine.SynchronizeP0(neutral, 190);
            for (int physicalBrake = 0; physicalBrake <= NotchController.EmergencyBrake; physicalBrake++)
            {
                var sample = Snapshot.FromHid(BitConverter.GetBytes(calibration.Samples[Calibration.Brake[physicalBrake]]));
                engine.Update(sample, 200 + physicalBrake * 20);
                engine.Update(sample, 210 + physicalBrake * 20);
                if (engine.StableBrake != Calibration.Brake[physicalBrake] || NotchController.MapBrake(engine.Output.Item2) != physicalBrake) return 1;
            }
            model.Synchronize(8);
            for (int i = 0; i < 5; i++) { if (model.Next(5, 8) != NotchCommand.PowerUp) return 1; model.Sent(NotchCommand.PowerUp); }
            for (int i = 0; i < 5; i++) { if (model.Next(0, 8) != NotchCommand.PowerDown) return 1; model.Sent(NotchCommand.PowerDown); }
            if (model.Power != 0 || model.Brake != 8) return 1;
            model.Synchronize(0);
            if (model.Next(0, NotchController.MapBrake(1)) != NotchCommand.BrakeUp) return 1;
            model.Sent(NotchCommand.BrakeUp);
            if (model.Brake != NotchController.HoldingBrake || model.Next(0, NotchController.MapBrake(1)) != NotchCommand.None) return 1;
            if (model.Next(0, NotchController.MapBrake(2)) != NotchCommand.BrakeUp) return 1;
            model.Sent(NotchCommand.BrakeUp);
            if (model.Next(0, NotchController.MapBrake(2)) != NotchCommand.None) return 1;
            model.Synchronize(NotchController.MapBrake(8));
            if (model.Brake != 8 || model.Next(0, NotchController.MapBrake(8)) != NotchCommand.None) return 1;
            if (model.Next(5, NotchController.MapBrake(9)) != NotchCommand.BrakeEmergency) return 1;
            model.Sent(NotchCommand.BrakeEmergency);
            if (model.Next(0, NotchController.MapBrake(8)) != NotchCommand.BrakeDown) return 1;
            model.Sent(NotchCommand.BrakeDown);
            if (model.Next(0, NotchController.MapBrake(8)) != NotchCommand.None) return 1;
            Console.WriteLine("PASS physical P0-P5 and brake B0-B8/EB decoding, 600 independent notch targets, sync gesture, HB/B7/EB mapping");
            return 0;
        }
    }
}
