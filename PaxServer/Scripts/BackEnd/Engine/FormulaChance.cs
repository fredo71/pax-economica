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

    // a draw in [0, 1). callSite is the call's position in the formula, so two draws in one formula differ.
    // locals are a comprehension's or a lambda's names: without them, every item would get the same draw
    public static double Draw(int seed, string valuePath, int turn, int callSite, IReadOnlyDictionary<string, Result> locals)
    {
        string coordinates = DescribeCoordinates(seed, valuePath, turn, callSite, locals);
        ulong hash = HashText(coordinates);
        ulong mixed = Mix(hash);
        ulong fraction = mixed >> (64 - FractionBits);
        return fraction / (double)(1UL << FractionBits);
    }

    // sorted by name, so the same locals always read the same
    static string DescribeCoordinates(int seed, string valuePath, int turn, int callSite, IReadOnlyDictionary<string, Result> locals)
    {
        StringBuilder coordinates = new();
        coordinates.Append(CultureInfo.InvariantCulture, $"{seed}|{valuePath}|{turn}|{callSite}");
        foreach (string name in locals.Keys.Order(StringComparer.Ordinal))
        {
            coordinates.Append(CultureInfo.InvariantCulture, $"|{name}={locals[name]}");
        }
        return coordinates.ToString();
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
