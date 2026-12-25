using System.Numerics;

namespace POE2Radar.Overlay.Menu;

/// <summary>
/// Mutable state of the in-overlay settings menu. Owned by <see cref="RadarApp"/> (via <see cref="SettingsMenu"/>)
/// and touched ONLY on the render/main thread: the window procedure (WM_LBUTTONDOWN / WM_MOUSEWHEEL /
/// WM_LBUTTONUP) runs inside <c>OverlayWindow.PumpMessages</c> on that same thread, then <c>RadarApp.Tick</c>
/// polls the cursor/button and the renderer draws + hit-tests the menu. No locking needed.
/// </summary>
internal sealed class MenuState
{
    /// <summary>Menu toggled on (Ctrl+F12). It is only DRAWN while PoE2 is also the foreground window.</summary>
    public bool Open;
    /// <summary>Index of the selected sidebar section.</summary>
    public int Section;
    /// <summary>Per-section content scroll offset (logical px).</summary>
    public readonly float[] Scroll = new float[16];
    /// <summary>Panel offset from the centred position (logical px) — set by dragging the header. Not persisted.</summary>
    public Vector2 PanelOffset;

    /// <summary>Id of the widget that owns the mouse (slider being dragged, header drag, scrollbar thumb), or null.</summary>
    public string? ActiveId;
    /// <summary>Drag anchor for <see cref="ActiveId"/> (meaning depends on the widget).</summary>
    public Vector2 DragAnchor;
    public float DragStartValue;

    // ── Input for the next frame (client pixels; converted to logical px by the menu). ──
    /// <summary>Cursor in overlay client pixels (polled each frame).</summary>
    public Vector2 MouseClient = new(-1f, -1f);
    /// <summary>Left button currently held (polled each frame).</summary>
    public bool MouseDown;
    /// <summary>A WM_LBUTTONDOWN delivered to the overlay since the last frame (client px). Clicks only arrive
    /// while the window is NOT click-through, i.e. the click really landed on the menu, never on the game.</summary>
    public Vector2? PendingClick;
    /// <summary>A WM_LBUTTONUP since the last frame (ends any drag even if the button poll missed it).</summary>
    public bool PendingRelease;
    /// <summary>Accumulated WM_MOUSEWHEEL delta since the last frame (120 per notch, positive = away from user).</summary>
    public float PendingWheel;

    /// <summary>Panel rect drawn last frame, in overlay CLIENT pixels — drives click-through and click routing.</summary>
    public Vortice.RawRectF PanelClient;
    public bool HasPanel;

    public bool PanelContains(float x, float y)
        => HasPanel && x >= PanelClient.Left && x < PanelClient.Right && y >= PanelClient.Top && y < PanelClient.Bottom;

    /// <summary>Reset transient interaction state (on open/close).</summary>
    public void ResetInteraction()
    {
        ActiveId = null;
        PendingClick = null;
        PendingRelease = false;
        PendingWheel = 0f;
        HasPanel = false;
    }
}
