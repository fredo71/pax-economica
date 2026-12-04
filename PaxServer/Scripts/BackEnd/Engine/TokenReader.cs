// cuts a formula into tokens. each token's kind is decided by its first character,
// then characters are read for as long as they still fit that kind
public static class TokenReader
{
    const char NearestHolderMarker = '@';

    static readonly Dictionary<string, TokenKind> Keywords = new()
    {
        ["and"] = TokenKind.And,
        ["or"] = TokenKind.Or,
        ["not"] = TokenKind.Not,
        ["in"] = TokenKind.In,
        ["if"] = TokenKind.If,
        ["else"] = TokenKind.Else,
        ["for"] = TokenKind.For,
        ["lambda"] = TokenKind.Lambda,
        ["True"] = TokenKind.True,
        ["False"] = TokenKind.False,
        ["None"] = TokenKind.None,
        ["def"] = TokenKind.Def,
        ["return"] = TokenKind.Return,
        ["elif"] = TokenKind.Elif,
        ["break"] = TokenKind.Break,
        ["continue"] = TokenKind.Continue,
    };

    // checked before the one-character symbols, so "**" is never read as two "*"
    static readonly Dictionary<string, TokenKind> TwoCharacterSymbols = new()
    {
        ["**"] = TokenKind.Power,
        ["//"] = TokenKind.FloorDivide,
        ["<="] = TokenKind.LessOrEqual,
        [">="] = TokenKind.GreaterOrEqual,
        ["=="] = TokenKind.Equal,
        ["!="] = TokenKind.NotEqual,
        ["->"] = TokenKind.Arrow,
    };

    static readonly Dictionary<char, TokenKind> OneCharacterSymbols = new()
    {
        ['+'] = TokenKind.Plus,
        ['-'] = TokenKind.Minus,
        ['*'] = TokenKind.Multiply,
        ['/'] = TokenKind.Divide,
        ['%'] = TokenKind.Remainder,
        ['<'] = TokenKind.Less,
        ['>'] = TokenKind.Greater,
        ['='] = TokenKind.NamedArgumentEquals,
        ['('] = TokenKind.OpenBracket,
        [')'] = TokenKind.CloseBracket,
        ['['] = TokenKind.OpenSquareBracket,
        [']'] = TokenKind.CloseSquareBracket,
        [','] = TokenKind.Comma,
        ['.'] = TokenKind.Dot,
        [':'] = TokenKind.Colon,
    };

    // the tokens end with an End token. null when part of the formula starts no token; the reason is added to problems
    public static List<Token>? ReadTokens(string formula, List<string> problems)
    {
        List<Token> tokens = [];
        int position = 0;
        SkipSpaces(formula, ref position);
        while (position < formula.Length)
        {
            Token? token = ReadToken(formula, ref position, problems);
            if (token == null) return null;
            tokens.Add(token);
            SkipSpaces(formula, ref position);
        }
        tokens.Add(new Token(TokenKind.End, "", position));
        return tokens;
    }

    static Token? ReadToken(string formula, ref int position, List<string> problems)
    {
        char first = formula[position];
        if (IsNameStart(first)) return ReadNameOrKeyword(formula, ref position);
        if (char.IsAsciiDigit(first)) return ReadNumber(formula, ref position);
        if (IsQuote(first)) return ReadText(formula, ref position, problems);
        if (first == NearestHolderMarker) return ReadNearestHolder(formula, ref position, problems);
        return ReadSymbol(formula, ref position, problems);
    }

    static Token ReadNameOrKeyword(string formula, ref int position)
    {
        int start = position;
        while (position < formula.Length && IsNameCharacter(formula[position])) position++;
        string word = formula[start..position];
        bool isKeyword = Keywords.TryGetValue(word, out TokenKind keywordKind);
        TokenKind kind = isKeyword ? keywordKind : TokenKind.Name;
        return new Token(kind, word, start);
    }

    // digits with at most one decimal point
    static Token ReadNumber(string formula, ref int position)
    {
        int start = position;
        bool hasDecimalPoint = false;
        while (position < formula.Length)
        {
            char next = formula[position];
            bool isFirstDecimalPoint = next == '.' && !hasDecimalPoint;
            bool fitsNumber = char.IsAsciiDigit(next) || isFirstDecimalPoint;
            if (!fitsNumber) break;
            if (isFirstDecimalPoint) hasDecimalPoint = true;
            position++;
        }
        return new Token(TokenKind.Number, formula[start..position], start);
    }

    // the token holds the text without its quotes. either quote works, as in Python
    static Token? ReadText(string formula, ref int position, List<string> problems)
    {
        int start = position;
        char quote = formula[start];
        int closingQuote = formula.IndexOf(quote, start + 1);
        bool isClosed = closingQuote != -1;
        if (!isClosed) return ReportProblem(start, "this text has no closing quote", problems);

        position = closingQuote + 1;
        string inside = formula[(start + 1)..closingQuote];
        return new Token(TokenKind.Text, inside, start);
    }

    // the token holds the kind without its @: "@Province" gives "Province"
    static Token? ReadNearestHolder(string formula, ref int position, List<string> problems)
    {
        int start = position;
        position++;
        int kindStart = position;
        while (position < formula.Length && char.IsAsciiLetter(formula[position])) position++;
        bool hasKind = position > kindStart;
        if (!hasKind) return ReportProblem(start, "@ must be followed by a holder kind, such as @Province", problems);
        return new Token(TokenKind.NearestHolder, formula[kindStart..position], start);
    }

    static Token? ReadSymbol(string formula, ref int position, List<string> problems)
    {
        int start = position;
        bool hasTwoCharactersLeft = position + 1 < formula.Length;
        if (hasTwoCharactersLeft)
        {
            string pair = formula.Substring(position, 2);
            bool isPair = TwoCharacterSymbols.TryGetValue(pair, out TokenKind pairKind);
            if (isPair)
            {
                position += 2;
                return new Token(pairKind, pair, start);
            }
        }

        char single = formula[position];
        bool isSingle = OneCharacterSymbols.TryGetValue(single, out TokenKind singleKind);
        if (!isSingle) return ReportProblem(start, $"'{single}' starts nothing this language knows", problems);
        position++;
        return new Token(singleKind, single.ToString(), start);
    }

    // always returns null, so a failing step can return this directly
    static Token? ReportProblem(int problemPosition, string reason, List<string> problems)
    {
        problems.Add($"at {problemPosition}: {reason}");
        return null;
    }

    static void SkipSpaces(string formula, ref int position)
    {
        while (position < formula.Length && char.IsWhiteSpace(formula[position])) position++;
    }

    static bool IsNameStart(char character) => char.IsAsciiLetter(character) || character == '_';

    static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character == '_';

    static bool IsQuote(char character) => character == '"' || character == '\'';
}
