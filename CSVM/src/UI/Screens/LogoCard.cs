using System;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Sticks;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Screens;

/// <summary>
/// CSVM's own logo, held on black after the engine's splash and ahead of the original's boot
/// sequence. It ends early on any press, by the boot sequence's own skip rule.
/// <see cref="Play"/> is the one call a caller makes.
/// </summary>
public sealed partial class LogoCard : Node
{
    /// <summary>How long the card holds when nobody skips it.</summary>
    public const double Seconds = 2.5;

    // Kept, not imported (logo-splash.png.import), like the engine's splash. Its source is
    // packaging/logo-splash.svg.
    private const string Picture = "res://logo-splash.png";

    private readonly StickSkip _stick = StickSkip.Live();
    private Action? _then;
    private double _left = Seconds;
    private bool _drawn;

    private LogoCard(Action then)
    {
        Name = "logo_card";
        _then = then;
    }

    /// <summary>Holds the card on <paramref name="host"/>, then runs <paramref name="then"/> with
    /// the card already gone.</summary>
    public static void Play(Node host, Action then) => host.AddChild(new LogoCard(then));

    /// <inheritdoc/>
    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = HudLayers.Board, Name = "logo_card_layer" };
        var black = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(black);
        var image = Image.LoadFromFile(Picture);
        if (image != null)
        {
            var picture = new TextureRect
            {
                Texture = ImageTexture.CreateFromImage(image),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            picture.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            layer.AddChild(picture);
        }
        else
        {
            Log.Warn("ui", $"logo card: {Picture} not loaded, skipped");
            _left = 0.0;
        }

        AddChild(layer);
        _stick.Prime();
        Log.Info("ui", $"logo card {Seconds}s");
    }

    /// <inheritdoc/>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (_then == null || !CinemaScreen.BootKeys.Skips(CinemaSkips.PressOf(@event, !Pads.InputBlocked)))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        Advance();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        _stick.Poll();
        if (_then == null)
        {
            return;
        }

        // The first frame's delta holds the launch's own setup, which would eat the hold before
        // the card is ever seen. The clock starts once the card is on screen.
        if (!_drawn)
        {
            _drawn = true;
            return;
        }

        _left -= delta;
        if (_left <= 0.0 || (_stick.Pressed && CinemaScreen.BootKeys.Skips(CinemaSkips.StickPress)))
        {
            Advance();
        }
    }

    private void Advance()
    {
        var then = _then;
        _then = null;
        QueueFree();
        then?.Invoke();
    }
}
