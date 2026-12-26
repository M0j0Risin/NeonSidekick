namespace NeonSidekick.Midi;

/// <summary>
/// The MIDI messages a button can be learned from (2026-11-12, the MIDI plan): a Note On (a key or pad), a Control Change (a pedal or
/// button that sends a CC, momentary or latching) and a Program Change (a footswitch's patch select). A Note Off is a <see cref="Note"/> with
/// value 0 (2026-12-26): a release, never learned; pitch bend, aftertouch, SysEx and the system messages are read past.
/// </summary>
public enum MidiKind
{
    Note,
    ControlChange,
    ProgramChange,
}

/// <summary>
/// One channel message as <see cref="MidiParser"/> decoded it: <paramref name="Channel"/> 1–16, <paramref name="Number"/> the note, the
/// controller or the program (0–127), <paramref name="Value"/> the velocity or the controller's value (a Program Change's is 0).
/// </summary>
public readonly record struct MidiMessage(MidiKind Kind, int Channel, int Number, int Value);

/// <summary>
/// What a binding is keyed by: the input's name (as <see cref="MidiNames.Normalize"/> leaves it), its <paramref name="Occurrence"/> among
/// inputs of that same name (0 for the first: two identical pedals share a name), and the message's kind, channel and number. The value
/// never takes part: a CC's press is its edge (<see cref="MidiEdge"/>).
/// </summary>
public sealed record MidiTrigger(string Device, int Occurrence, MidiKind Kind, int Channel, int Number)
{
    /// <summary>Whether <paramref name="other"/> is the same button on the same device, the device's name compared as <see cref="MidiNames.Same"/> does.</summary>
    public bool SameButton(MidiTrigger other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Kind == other.Kind && Channel == other.Channel && Number == other.Number && Occurrence == other.Occurrence && MidiNames.Same(Device, other.Device);
    }
}

/// <summary>An input as the system lists it: <paramref name="Index"/> its place in that listing (the backend's handle to open it by), <paramref name="Name"/> its name.</summary>
public sealed record MidiInputInfo(int Index, string Name);

/// <summary>Device names (2026-11-12): how two spellings of one input are matched.</summary>
public static class MidiNames
{
    /// <summary>
    /// <paramref name="name"/> trimmed, with the number Windows puts before the second of a kind (and later ones) taken off, so a
    /// pedal plugged into another port, or listed after an identical one, keeps its bindings. Pure.
    /// <para>Both spellings (2026-11-14, the user's STARRYPAD MINIs): <c>2- FS-4</c> and <c>2 - STARRYPAD MINI</c>, and the number inside a
    /// further port's parentheses, <c>MIDIIN2 (3 - STARRYPAD MINI)</c>. Windows counts on at each replug (2, then 3, then 4), so a name
    /// kept with its number never matched the pad once it came back.</para>
    /// </summary>
    public static string Normalize(string? name)
    {
        string text = WithoutNumber((name ?? "").Trim());
        int open = text.IndexOf('(', StringComparison.Ordinal);
        if (open > 0 && text.EndsWith(')'))
        {
            text = text[..(open + 1)] + WithoutNumber(text[(open + 1)..^1].Trim()) + ")";
        }

        return text;
    }

    /// <summary><paramref name="text"/> without a leading <c>N- </c> or <c>N - </c> (one to three digits); otherwise as it is.</summary>
    private static string WithoutNumber(string text)
    {
        int digits = 0;
        while (digits < text.Length && char.IsAsciiDigit(text[digits]))
        {
            digits++;
        }

        if (digits is 0 or > 3)
        {
            return text;
        }

        int dash = digits;
        while (dash < text.Length && text[dash] == ' ')
        {
            dash++;
        }

        return dash + 1 < text.Length && text[dash] == '-' && text[dash + 1] == ' ' ? text[(dash + 2)..].TrimStart() : text;
    }

    /// <summary>Whether two names are one input's: <see cref="Normalize"/>d, case ignored. Pure.</summary>
    public static bool Same(string? a, string? b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Each of <paramref name="inputs"/>' occurrence among the inputs of its name: 0 for the first of a name, 1 for the second, in the
    /// order listed. Pure.
    /// </summary>
    public static IReadOnlyList<int> Occurrences(IReadOnlyList<MidiInputInfo> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new int[inputs.Count];
        for (int i = 0; i < inputs.Count; i++)
        {
            string key = Normalize(inputs[i].Name);
            seen.TryGetValue(key, out int count);
            result[i] = count;
            seen[key] = count + 1;
        }

        return result;
    }
}

/// <summary>
/// Raw MIDI bytes into <see cref="MidiMessage"/>s (2026-11-12), one parser per input: a Windows <c>MIM_DATA</c> word and a Mac packet
/// both come through here, so one rule serves both. Running status is followed (a packet may hold several messages with the status sent
/// once); realtime bytes (0xF8–0xFF: clock, start, stop, active sensing) are skipped wherever they fall, even between a message's data
/// bytes, and leave the running status alone; SysEx (0xF0 … 0xF7) and the other system common messages are skipped whole and end the
/// running status, as the MIDI spec says. A Note Off, and a Note On with velocity 0, is a <see cref="MidiKind.Note"/> with value 0 (2026-12-26:
/// a held button's release; dropped until then); pitch bend and aftertouch are read past. Not thread-safe: each input's pump feeds its own.
/// </summary>
public sealed class MidiParser
{
    private int _status;      // the running status (0x80–0xEF), 0 for none
    private bool _skipping;   // inside SysEx or a system common message's data
    private int _first = -1;  // the first data byte of a two-byte message, -1 for none yet

    /// <summary>The messages in <paramref name="bytes"/>, added to <paramref name="into"/> in order; a message cut across two calls is completed by the second.</summary>
    public void Feed(ReadOnlySpan<byte> bytes, List<MidiMessage> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        foreach (byte b in bytes)
        {
            if (b >= 0xF8)
            {
                continue;   // realtime: anywhere, nothing else changes
            }

            if (b >= 0xF0)
            {
                // SysEx and the system common messages: skipped to the next status byte, the running status ended. 0xF7 (end of SysEx) and
                // 0xF6 (tune request) have no data, which the skip handles the same.
                _status = 0;
                _first = -1;
                _skipping = b != 0xF7 && b != 0xF6;
                continue;
            }

            if (b >= 0x80)
            {
                _status = b;
                _first = -1;
                _skipping = false;
                continue;
            }

            if (_skipping || _status == 0)
            {
                continue;
            }

            int type = _status & 0xF0;
            int channel = (_status & 0x0F) + 1;
            if (type is 0xC0 or 0xD0)
            {
                if (type == 0xC0)
                {
                    into.Add(new MidiMessage(MidiKind.ProgramChange, channel, b, 0));
                }

                continue;   // one data byte; the running status stays for the next
            }

            if (_first < 0)
            {
                _first = b;
                continue;
            }

            int first = _first;
            _first = -1;
            switch (type)
            {
                case 0x90:
                    into.Add(new MidiMessage(MidiKind.Note, channel, first, b));
                    break;
                case 0x80:
                    into.Add(new MidiMessage(MidiKind.Note, channel, first, 0));   // its velocity is how fast the key came up: never a press
                    break;
                case 0xB0:
                    into.Add(new MidiMessage(MidiKind.ControlChange, channel, first, b));
                    break;
            }
        }
    }
}

/// <summary>What a message is for its button (2026-12-26): nothing, the press, or the release.</summary>
public enum MidiEdgeKind
{
    /// <summary>A repeat while held, a knob's value, a CC let go that was never pressed.</summary>
    None,

    Press,

    Release,
}

/// <summary>
/// When a message is a press (2026-11-12, the MIDI plan) or a release (2026-12-26, the held actions). A note by its value: above 0 a press, 0 a
/// release. A Control Change by its edges: a press as its value goes from below <see cref="Threshold"/> to it or above, a release as it goes
/// back, so a momentary pedal (127 down, 0 up) gives one of each, a latching one a press on each "on" and a release on each "off", and a knob
/// swept past halfway one press. A CC never seen counts as off. A Program Change is always a press and has no release. A pedal with its
/// polarity inverted (0 down, 127 up) has the two swapped, still once each. Not thread-safe: the board's pump calls it.
/// </summary>
public sealed class MidiEdge
{
    /// <summary>The value a CC must reach to be "on".</summary>
    public const int Threshold = 64;

    private readonly Dictionary<(string Input, int Channel, int Number), bool> _on = [];

    /// <summary>What <paramref name="message"/> from the input <paramref name="input"/> (any stable key for it) is for its button.</summary>
    public MidiEdgeKind Judge(string input, MidiMessage message)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (message.Kind != MidiKind.ControlChange)
        {
            return message.Kind == MidiKind.Note && message.Value == 0 ? MidiEdgeKind.Release : MidiEdgeKind.Press;
        }

        var key = (input, message.Channel, message.Number);
        bool on = message.Value >= Threshold;
        bool was = _on.TryGetValue(key, out bool known) && known;
        _on[key] = on;
        return on == was ? MidiEdgeKind.None : on ? MidiEdgeKind.Press : MidiEdgeKind.Release;
    }

    /// <summary>Every CC back to off: an input closed and opened again starts fresh.</summary>
    public void Forget(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        foreach (var key in _on.Keys.Where(k => string.Equals(k.Input, input, StringComparison.Ordinal)).ToList())
        {
            _on.Remove(key);
        }
    }
}
