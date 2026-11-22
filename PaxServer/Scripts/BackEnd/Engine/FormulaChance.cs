using System.Globalization;
using System.Text;

// randomness as a pure function of where it is drawn (engineSpec.md §2 Chance), never a stream: the same coordinates
// always give the same draw, so nothing is consumed, the order of evaluation cannot matter, and a tick replays exactly.
// string.GetHashCode is not used: .NET changes it every time the program starts, which would break replays
public static class FormulaChance
{
    const ulong FnvOffset = 14695981039346656037;
    const ulong FnvPrime = 1099511628211;
    const int FractionBits = 53;                  // a double holds 53 bits of fraction exactly
    const ulong SplitMixFirstMultiplier = 0xbf58476d1ce4e5b9;
    const ulong SplitMixSecondMultiplier = 0x94d049bb133111eb;

    // a draw in [0, 1), at a place given by DescribePlace
    public static double Draw(int seed, int turn, string place)
    {
        string coordinates = FormattableString.Invariant($"{seed}|{turn}|{place}");
        ulong hash = HashText(coordinates);
        ulong mixed = Mix(hash);
        ulong fraction = mixed >> (64 - FractionBits);
        return fraction / (double)(1UL << FractionBits);
    }

    // where a call stands: callSite is its position in the formula, so two draws in one formula differ, and locals are
    // the names a comprehension, a lambda or a function holds, sorted so the same locals always read the same: without
    // them, every item would get the same draw. calledFrom puts a function's draws under the call that ran it
    public static string DescribePlace(string calledFrom, string valuePath, int callSite, IReadOnlyDictionary<string, Result> locals)
    {
        StringBuilder place = new(calledFrom);
        place.Append(CultureInfo.InvariantCulture, $">{valuePath}|{callSite}");
        foreach (string name in locals.Keys.Order(StringComparer.Ordinal))
        {
            place.Append(CultureInfo.InvariantCulture, $"|{name}={locals[name]}");
        }
        return place.ToString();
    }

    // FNV-1a over the text's UTF-8 bytes
    static ulong HashText(string text)
    {
        ulong hash = FnvOffset;
        foreach (byte character in Encoding.UTF8.GetBytes(text))
        {
            hash ^= character;
            hash *= FnvPrime;
        }
        return hash;
    }

    // SplitMix64's finish, so texts differing by one character still give unrelated draws
    static ulong Mix(ulong hash)
    {
        hash ^= hash >> 30;
        hash *= SplitMixFirstMultiplier;
        hash ^= hash >> 27;
        hash *= SplitMixSecondMultiplier;
        hash ^= hash >> 31;
        return hash;
    }
}
