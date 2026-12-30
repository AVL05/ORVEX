namespace PhoneBox.Agent;

/// <summary>The three things the pilot's multimedia page needs from the mixer, each failing closed.</summary>
public sealed partial class ControlDeck
{
    internal DeckAudio PilotAudio()
    {
        try { return _native.Audio(); } catch { return new(false, "Windows audio is unavailable", [], []); }
    }

    internal bool PilotSetDevice(string id, int? volume, bool? muted)
    {
        try { return _native.Device(id, volume, muted); } catch { return false; }
    }

    internal bool PilotSetDefaultOutput(string id)
    {
        try { return _native.DefaultDevice(id); } catch { return false; }
    }

    internal bool PilotSetSession(string id, int? volume, bool? muted)
    {
        try { return _native.Session(id, volume, muted); } catch { return false; }
    }
}
