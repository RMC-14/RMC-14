using Content.Shared.Popups;

namespace Content.Client._RMC14.Popups;

public sealed class RMCPopupDeluxeStream
{
    public readonly Queue<RMCPopupDeluxeLine> Lines = new();
    public readonly List<(string Message, PopupType Type)> Waiting = new();
    public TimeSpan LastLineAt;
    public float Side;

    public bool Empty => Lines.Count == 0 && Waiting.Count == 0;

    public void Clear()
    {
        Lines.Clear();
        Waiting.Clear();
    }
}

/// <param name="Side">minus 1 is left and 1 is right</param>
public readonly record struct RMCPopupDeluxeLine(string Message, PopupType Type, TimeSpan StartedAt, float Side);
