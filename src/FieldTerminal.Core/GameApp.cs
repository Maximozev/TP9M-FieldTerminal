using System;
using System.Collections.Generic;
using System.Globalization;

namespace FieldTerminal.Core;

/// <summary>What is to be heard. Set: a block has landed.</summary>
public enum GameCue { None, Eat, Bonus, Crash, Record, Set }
public enum GameStage { Menu, Ready, Playing, Paused, Over }

/// <summary>The card with the lines of a menu, over the field of a game. In units of the page.</summary>
public static class GameMenu
{
    public const float Wide = 176f, LineHigh = 25f, LineGap = 4f, TitleHigh = 27f, BelowHigh = 19f, Around = 8f;

    public static float High(int lines) => 2f * Around + TitleHigh + BelowHigh + lines * (LineHigh + LineGap) - LineGap;
    /// <summary>From the top of the card.</summary>
    public static float LineY(int line) => Around + TitleHigh + BelowHigh + line * (LineHigh + LineGap);
}

/// <summary>What every game on the PDA has: its menus, the countdown, the points and the best ones. A round waits when the player has to look elsewhere.</summary>
public abstract class GameApp(Func<string> get, Action<string> set, Random? random)
{
    /// <summary>So long each of the three numbers is shown before it goes on.</summary>
    public const float Count = 0.45f;
    /// <summary>After so long without a picture the player was somewhere else.</summary>
    private const float Gone = 0.5f;

    protected readonly Random Chance = random ?? new();
    private float _since, _seen = -1f;
    private string? _read;

    public GameStage Stage { get; private set; }
    public int Points { get; protected set; }
    public int Best { get; private set; }
    /// <summary>This round has beaten the best one.</summary>
    public bool IsRecord { get; private set; }
    /// <summary>What is picked in the menu.</summary>
    public int Picked { get; private set; }
    /// <summary>The keys steer the game, and do nothing else.</summary>
    public bool Steers => Stage is GameStage.Playing or GameStage.Ready;
    /// <summary>For how long the app is in this stage.</summary>
    public float Seconds => _since;
    /// <summary>3, 2, 1 before it goes on.</summary>
    public int Left => Stage == GameStage.Ready ? Math.Max(1, 3 - (int)(_since / Count)) : 0;

    // ------------------------------------------------------------ what a game says about itself

    protected abstract string Name { get; }
    /// <summary>Below the name, as long as there are no best points.</summary>
    protected abstract string Aim { get; }
    /// <summary>The two lines of the menu that change something, and what a press on one does.</summary>
    protected abstract string First { get; }
    protected abstract string Second { get; }
    protected abstract void Change(int line);
    /// <summary>What it remembers beside the best points: a few numbers with spaces between them. What cannot be read is -1.</summary>
    protected abstract string Kept { get; }
    protected abstract void Keep(int first, int second);
    protected abstract void Begin();
    protected abstract void Drop();
    protected abstract bool IsWon { get; }
    /// <summary>The game goes on by this much. It calls <see cref="End"/> when it is over.</summary>
    protected abstract GameCue Play(float seconds);

    /// <summary>What the two lines are set to, as one number.</summary>
    public abstract int Switches { get; }

    // ------------------------------------------------------------ the keys

    /// <summary>One of the four was pressed.</summary>
    public abstract bool Turn(SnakeWay way);
    /// <summary>Which of them are down, in every frame in which the keys steer.</summary>
    public virtual void Hold(bool left, bool right, bool down) { }
    /// <summary>The key for all the way down. False: this game has none.</summary>
    public virtual bool Throw() => false;

    // ------------------------------------------------------------ what it remembers

    /// <summary>One line of text. What cannot be read is as in a new game.</summary>
    public void Read()
    {
        string text = get() ?? "";
        if (text == _read) return;
        _read = text;
        string[] parts = text.Split(' ');
        int Part(int i) => parts.Length > i && int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;
        Best = Math.Max(0, Part(0));
        Keep(Part(1), Part(2));
    }

    protected void Save() => set(_read = $"{Best.ToString(CultureInfo.InvariantCulture)} {Kept}");

    // ------------------------------------------------------------ the menus

    public IReadOnlyList<string> Lines => Stage switch
    {
        GameStage.Menu => ["Play", First, Second],
        GameStage.Paused => ["Continue", "New game", "Main menu"],
        GameStage.Over => ["Play again", "Main menu"],
        _ => [],
    };

    /// <summary>The buttons ask this in every frame.</summary>
    public int LineCount => Stage switch { GameStage.Menu or GameStage.Paused => 3, GameStage.Over => 2, _ => 0 };

    public bool Pick(int line)
    {
        if (!IsSettled || line == Picked || line < 0 || line >= LineCount) return false;
        Picked = line;
        return true;
    }

    public void Choose()
    {
        if (!IsSettled) return;
        switch (Stage, Picked)
        {
            case (GameStage.Menu, 1 or 2): Change(Picked); Save(); break;
            case (GameStage.Paused, 0): Enter(GameStage.Ready); break;
            case (GameStage.Paused, 2) or (GameStage.Over, 1): Leave(); break;
            case (GameStage.Menu, 0) or (GameStage.Paused, 1) or (GameStage.Over, 0):
                (Points, IsRecord) = (0, false);
                Begin();
                Enter(GameStage.Ready);
                break;
        }
    }

    /// <summary>In the first moment after the end the keys still mean the game that is gone.</summary>
    private bool IsSettled => Stage != GameStage.Over || _since > 0.7f;

    /// <summary>One step back: from a game to its menu. False: there is nothing before this.</summary>
    public bool Back()
    {
        if (Steers) { Pause(); return true; }
        if (Stage == GameStage.Menu) return false;
        if (Stage == GameStage.Paused) return false; // it waits there for the next time
        if (IsSettled) Leave();
        return true;
    }

    private void Leave()
    {
        Drop();
        Enter(GameStage.Menu);
    }

    private void Enter(GameStage stage) => (Stage, Picked, _since) = (stage, 0, 0f);

    /// <summary>What stands over the menu, and below it in small letters.</summary>
    public (string Title, string Below) Heading => Stage switch
    {
        GameStage.Paused => ("Paused", $"{Points} points"),
        GameStage.Over => (IsWon ? "You did it!" : IsRecord ? "New best" : "Game over", IsRecord || Best == 0 ? $"{Points} points" : $"{Points} points, best {Best}"),
        _ => (Name, Best > 0 ? $"Best {Best}" : Aim),
    };

    // ------------------------------------------------------------ the game

    /// <summary>The player looks elsewhere, or wants to.</summary>
    public bool Pause()
    {
        if (!Steers) return false;
        Enter(GameStage.Paused);
        return true;
    }

    /// <returns>What is heard at the end: a new best, or only the end.</returns>
    protected GameCue End()
    {
        IsRecord = Points > Best;
        if (IsRecord) { Read(); Best = Points; Save(); }
        Enter(GameStage.Over);
        return IsRecord ? GameCue.Record : GameCue.Crash;
    }

    /// <summary>Every frame in which it is seen. It knows itself when the last one was, also when the page was made anew in between.</summary>
    /// <returns>The seconds that have gone by.</returns>
    public float StepTo(float now, bool held, out GameCue heard)
    {
        float seconds = _seen < 0f ? 0f : Math.Max(0f, now - _seen);
        _seen = now;
        heard = Step(seconds, held);
        return seconds;
    }

    /// <param name="seconds">Since the last one. After a gap the game waits.</param>
    /// <param name="held">The keys still reach it: the PDA is up, and nothing else is open.</param>
    public GameCue Step(float seconds, bool held = true)
    {
        if ((seconds > Gone || !held) && Pause()) return GameCue.None;
        _since += seconds;
        if (Stage == GameStage.Ready) { if (_since >= 3f * Count) (Stage, _since) = (GameStage.Playing, 0f); return GameCue.None; }
        return Stage == GameStage.Playing ? Play(seconds) : GameCue.None;
    }
}
