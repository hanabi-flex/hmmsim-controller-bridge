namespace MetroBridge.Jrets
{
    internal sealed class SyncGesture
    {
        private const int SingleDelayMs = 200;
        private const int ChordHoldMs = 1000;
        private const PhysicalButton Chord = PhysicalButton.Select | PhysicalButton.Start;
        private PhysicalButton solo;
        private long soloSince, chordSince = -1;
        private bool chordSeen, completed, soloExposed;
        public bool BlocksOutput => chordSeen;
        public PhysicalButton Active { get; private set; }
        public PhysicalButton Tap { get; private set; }

        // Returns true once per long chord. The caller toggles synchronization.
        public bool Update(PhysicalButton buttons, bool foreground, long now)
        {
            var current = buttons & Chord;
            Active = Tap = PhysicalButton.None;
            if (!foreground)
            {
                chordSeen = current != PhysicalButton.None;
                completed = chordSeen;
                chordSince = -1;
                solo = PhysicalButton.None;
                return false;
            }
            if (current == Chord)
            {
                chordSeen = true;
                solo = PhysicalButton.None;
                if (chordSince < 0) chordSince = now;
                if (!completed && now - chordSince >= ChordHoldMs)
                {
                    completed = true;
                    return true;
                }
                return false;
            }
            chordSince = -1;
            if (chordSeen)
            {
                // Suppress both releases, including when one button is released first.
                if (current == PhysicalButton.None) chordSeen = completed = false;
                return false;
            }
            if (current != solo)
            {
                if (solo != PhysicalButton.None && !soloExposed) Tap = solo;
                solo = current;
                soloSince = now;
                soloExposed = false;
            }
            if (solo != PhysicalButton.None && now - soloSince >= SingleDelayMs)
            {
                Active = solo;
                soloExposed = true;
            }
            return false;
        }
    }
}
