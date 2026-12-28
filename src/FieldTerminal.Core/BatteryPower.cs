using System;

namespace FieldTerminal.Core;

public enum PowerNews { Nothing, StartsUp, Dies }

/// <summary>
/// The screen of a PDA that runs on a battery. Without a charged one the thumb presses the button once, the screen says why
/// nothing happens and goes dark again. With one it starts slowly the first time, and after its battery was out.
/// </summary>
public sealed class BatteryPower
{
    /// <summary>So long the screen says why it stays dark.</summary>
    public const float TellsWhy = 5f;

    private bool _tried, _cold = true;
    private float _why;
    private string? _battery;

    /// <summary>The screen says what is wrong with the battery.</summary>
    public bool SaysWhy => _why > 0f;

    /// <summary>Whether the thumb goes to the button: not again and again while there is no power.</summary>
    public bool Wants(bool wanted, bool charged) => wanted && (charged || !_tried);

    /// <summary>The player presses something on the dark PDA: the thumb tries the button once more.</summary>
    public void Ask() => _tried = false;

    /// <summary>It is taken out.</summary>
    public void TakenOut() => (_tried, _why) = (false, 0f);

    /// <summary>After the switch has moved.</summary>
    /// <param name="battery">Which one is inside, or null.</param>
    /// <param name="charged">It has something left, and the PDA runs on it.</param>
    public PowerNews Step(float seconds, PowerSwitch power, string? battery, bool charged)
    {
        _why = Math.Max(0f, _why - seconds);
        if (battery != null)
        {
            _cold |= _battery != null && _battery != battery;
            _battery = battery;
        }
        if (charged)
        {
            (_tried, _why) = (false, 0f);
            if (!_cold || !power.IsLit) return PowerNews.Nothing;
            _cold = false;
            return PowerNews.StartsUp;
        }
        if (!power.IsLit) return PowerNews.Nothing;
        power.Cut();
        (_tried, _cold, _why) = (true, true, TellsWhy);
        return PowerNews.Dies;
    }
}
