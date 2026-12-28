using System;

namespace FieldTerminal.Core;

public enum PdaPage { Map, Tasks, Notices, Stats, Settings }

public static class PdaPages
{
    public const int Count = 5;

    /// <summary>The next page that is switched on, or the same page at either end.</summary>
    public static PdaPage Beside(PdaPage page, int direction, Func<PdaPage, bool> shown)
    {
        int step = Math.Sign(direction);
        if (step != 0)
            for (int i = (int)page + step; i >= 0 && i < Count; i += step)
                if (shown((PdaPage)i)) return (PdaPage)i;
        return page;
    }

    /// <summary>For the single key that goes through all pages.</summary>
    public static PdaPage After(PdaPage page, Func<PdaPage, bool> shown)
    {
        for (int i = 1; i < Count; i++)
            if (shown((PdaPage)(((int)page + i) % Count))) return (PdaPage)(((int)page + i) % Count);
        return page;
    }

    /// <summary>The page the PDA opens on.</summary>
    public static PdaPage First(PdaStart start, PdaPage last) => start switch
    {
        PdaStart.Map => PdaPage.Map, PdaStart.Tasks => PdaPage.Tasks, PdaStart.Diary => PdaPage.Notices, PdaStart.Stats => PdaPage.Stats, _ => last,
    };
}
