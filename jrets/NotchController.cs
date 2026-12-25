using System;

namespace MetroBridge.Jrets
{
    public enum NotchCommand { None, PowerUp, PowerDown, BrakeUp, BrakeDown, BrakeEmergency }

    // Xbox360 Basic uses relative native Steam Input actions. These are assumed
    // game positions, established by the driver while looking at the game HUD.
    public sealed class NotchController
    {
        public const int MaximumPower = 5;
        public const int HoldingBrake = 1;
        public const int EmergencyBrake = 9;
        public bool Synchronized { get; private set; }
        public int Power { get; private set; }
        public int Brake { get; private set; }

        public static int MapBrake(int physicalBrake)
        {
            if (physicalBrake < 0 || physicalBrake > 9) throw new ArgumentOutOfRangeException(nameof(physicalBrake));
            // Physical B0..B8, EB correspond to JRETS N, HB, B1..B7, EB in order.
            return physicalBrake;
        }

        public void Synchronize(int brake)
        {
            if (brake < 0 || brake > EmergencyBrake) throw new ArgumentOutOfRangeException(nameof(brake));
            Power = 0;
            Brake = brake;
            Synchronized = true;
        }

        public void Invalidate() { Synchronized = false; }

        public NotchCommand Next(int targetPower, int targetBrake)
        {
            if (!Synchronized) return NotchCommand.None;
            if (targetPower < 0 || targetPower > MaximumPower || targetBrake < 0 || targetBrake > EmergencyBrake)
                throw new ArgumentOutOfRangeException("Invalid JRETS notch");

            // The native emergency command also returns the power handle to N.
            if (targetBrake == EmergencyBrake)
                return Brake == EmergencyBrake && Power == 0 ? NotchCommand.None : NotchCommand.BrakeEmergency;
            if (Brake == EmergencyBrake) return NotchCommand.BrakeDown;
            if (targetPower < Power) return NotchCommand.PowerDown;
            if (targetBrake > Brake) return NotchCommand.BrakeUp;
            if (targetPower > Power) return NotchCommand.PowerUp;
            if (targetBrake < Brake) return NotchCommand.BrakeDown;
            return NotchCommand.None;
        }

        public void Sent(NotchCommand command)
        {
            switch (command)
            {
                case NotchCommand.PowerUp: Power++; break;
                case NotchCommand.PowerDown: Power--; break;
                case NotchCommand.BrakeUp: Brake++; break;
                case NotchCommand.BrakeDown: Brake--; break;
                case NotchCommand.BrakeEmergency: Power = 0; Brake = EmergencyBrake; break;
            }
        }
    }
}
