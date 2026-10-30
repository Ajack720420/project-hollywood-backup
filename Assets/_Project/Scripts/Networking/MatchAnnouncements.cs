namespace ProjectHollywood.Networking
{
    public enum RaidStage : byte { None = 0, Incoming = 1, GateOpen = 2 }

    // Append new kinds: existing values are part of the network protocol.
    public enum AnnouncementKind : byte
    {
        Info = 0, Leak = 1, Elimination = 2, Escape = 3, Raid = 4, Shred = 5,
        Stun = 6, Dare = 7, Deal = 8, Event = 9, Clock = 10, PhoneMoved = 11
    }
}
