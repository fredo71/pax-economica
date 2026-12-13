// reads a scenario function's source lines (engineSpec.md §2, Functions): the def line, then the body, whose blocks are
// set by indentation as in Python. each line is cut into tokens on its own, and the parts of it that are expressions
// (after return, between if and :) are built into trees by SyntaxTreeBuilder. a problem names the function and the line;
// reading stops at the first one, since the lines after a broken block cannot be placed
public static class FunctionReader
{
    const char CommentMarker = '#';
    const char Space = ' ';
    const char Tab = '\t';
    const string AppendMethod = "append";
    const string WhileWord = "while";

    // a source line cut into tokens, with how far it is indented
    record CodeLine(SourceLine Source, int Indent, List<Token> Tokens);

    // null when the function cannot be read; its problems are added to the list
    public static ScenarioFunction? ReadFunction(string functionName, IReadOnlyList<string> sourceLines, List<string> problems)
    {
        List<CodeLine>? lines = CutLines(functionName, sourceLines, problems);
        if (lines == null) return null;
        if (lines.Count == 0) return Refuse(problems, functionName, null, "has no lines");

        CodeLine header = lines[0];
        if (header.Indent != 0) return Refuse(problems, functionName, header.Source, "the def line must not be indented");
        (List<FunctionParameter> Parameters, SyntaxNode ResultType)? signature = ReadHeader(functionName, header, problems);
        if (signature == null) return null;

        bool hasBody = lines.Count > 1 && lines[1].Indent > 0;
        if (!hasBody) return Refuse(problems, functionName, header.Source, "has no indented body");
        int index = 1;
        List<Statement>? body = ReadBlock(functionName, lines, ref index, lines[1].Indent, problems);
        if (body == null) return null;
        if (index < lines.Count) return Refuse(problems, functionName, lines[index].Source, "is outside the function's body: every line after the def is indented");
        return new ScenarioFunction(functionName, signature.Value.Parameters, signature.Value.ResultType, body);
    }

    // blank lines and comment lines are left out. a tab is refused, since how wide it is cannot be agreed on
    static List<CodeLine>? CutLines(string functionName, IReadOnlyList<string> sourceLines, List<string> problems)
    {
        List<CodeLine> lines = [];
        for (int lineIndex = 0; lineIndex < sourceLines.Count; lineIndex++)
        {
            string text = sourceLines[lineIndex];
            SourceLine source = new(lineIndex + 1, text.Trim());
            string unindented = text.TrimStart(Space);
            bool isBlank = unindented.Trim().Length == 0 || unindented.StartsWith(CommentMarker);
            if (isBlank) continue;
            if (text.Contains(Tab)) return Refuse<List<CodeLine>>(problems, functionName, source, "indents with a tab: use spaces");

            List<string> readingProblems = [];
            List<Token>? tokens = TokenReader.ReadTokens(unindented, readingProblems);
            if (tokens == null)
            {
                problems.Add($"{FormulaNames.WriteStatementPath(functionName, source)}: \"{source.Text}\" {string.Join("; ", readingProblems)}");
                return null;
            }
            int indent = text.Length - unindented.Length;
            lines.Add(new CodeLine(source, indent, tokens));
        }
        return lines;
    }

    // def name(parameter: type, ...) -> type:
    static (List<FunctionParameter>, SyntaxNode)? ReadHeader(string functionName, CodeLine header, List<string> problems)
    {
        List<Token> tokens = header.Tokens;
        bool startsLikeDef = tokens.Count > 3 && tokens[0].Kind == TokenKind.Def && tokens[1].Kind == TokenKind.Name && tokens[2].Kind == TokenKind.OpenBracket;
        if (!startsLikeDef) return RefuseHeader(problems, functionName, header, "the first line must be: def name(parameter: type, ...) -> type:");
        if (tokens[1].Text != functionName) return RefuseHeader(problems, functionName, header, $"the def names {tokens[1].Text}, but the function is filed as {functionName}");

        List<FunctionParameter> parameters = [];
        int position = 3;
        bool hasNoParameters = tokens[position].Kind == TokenKind.CloseBracket;
        while (!hasNoParameters)
        {
            bool isNamedParameter = tokens[position].Kind == TokenKind.Name && tokens[position + 1].Kind == TokenKind.Colon;
            if (!isNamedParameter) return RefuseHeader(problems, functionName, header, "each parameter is written name: type");
            string parameterName = tokens[position].Text;
            position += 2;
            int typeEnd = FindAtTopLevel(tokens, position, TokenKind.Comma, TokenKind.CloseBracket);
            SyntaxNode? parameterType = BuildExpression(functionName, header.Source, tokens, position, typeEnd, problems);
            if (parameterType == null) return null;
            parameters.Add(new FunctionParameter(parameterName, parameterType));
            position = typeEnd;
            if (tokens[position].Kind == TokenKind.CloseBracket) break;
            position++;
        }

        position++;
        bool hasArrow = tokens[position].Kind == TokenKind.Arrow;
        if (!hasArrow) return RefuseHeader(problems, functionName, header, "the result's type is written after ->: def name(...) -> float:");
        int colon = FindClosingColon(tokens);
        if (colon < 0) return RefuseHeader(problems, functionName, header, "the def line ends with :");
        SyntaxNode? resultType = BuildExpression(functionName, header.Source, tokens, position + 1, colon, problems);
        if (resultType == null) return null;
        return (parameters, resultType);
    }

    // every line at exactly this indent, and the blocks nested under them. index is left on the first line after the block
    static List<Statement>? ReadBlock(string functionName, List<CodeLine> lines, ref int index, int indent, List<string> problems)
    {
        List<Statement> statements = [];
        while (index < lines.Count && lines[index].Indent >= indent)
        {
            CodeLine line = lines[index];
            if (line.Indent > indent) return Refuse<List<Statement>>(problems, functionName, line.Source, "is indented more than the line before it");
            Statement? statement = ReadStatement(functionName, lines, ref index, indent, problems);
            if (statement == null) return null;
            statements.Add(statement);
        }
        return statements;
    }

    static Statement? ReadStatement(string functionName, List<CodeLine> lines, ref int index, int indent, List<string> problems)
    {
        CodeLine line = lines[index];
        List<Token> tokens = line.Tokens;
        Token first = tokens[0];
        int end = tokens.Count - 1;

        if (first.Kind == TokenKind.Return)
        {
            index++;
            SyntaxNode? returned = BuildExpression(functionName, line.Source, tokens, 1, end, problems);
            return returned == null ? null : new ReturnStatement(returned, line.Source);
        }
        if (first.Kind is TokenKind.Break or TokenKind.Continue)
        {
            index++;
            bool isAlone = tokens.Count == 2;
            if (!isAlone) return Refuse<Statement>(problems, functionName, line.Source, $"{first.Text} stands alone on its line");
            return first.Kind == TokenKind.Break ? new BreakStatement(line.Source) : new ContinueStatement(line.Source);
        }
        if (first.Kind == TokenKind.For) return ReadFor(functionName, lines, ref index, indent, problems);
        if (first.Kind == TokenKind.If) return ReadIf(functionName, lines, ref index, indent, problems);
        if (first.Kind is TokenKind.Elif or TokenKind.Else) return Refuse<Statement>(problems, functionName, line.Source, $"{first.Text} comes only after an if");
        if (first.Kind == TokenKind.Def) return Refuse<Statement>(problems, functionName, line.Source, "a function cannot define another inside it");
        if (first is { Kind: TokenKind.Name, Text: WhileWord }) return Refuse<Statement>(problems, functionName, line.Source, "while is not allowed: loop over a list, or over range(n), which always ends");

        index++;
        int equals = FindAtTopLevel(tokens, 0, TokenKind.NamedArgumentEquals);
        bool isAssignment = equals < end;
        if (isAssignment) return ReadAssignment(functionName, line, equals, problems);
        return ReadAppend(functionName, line, problems);
    }

    // for name in items:
    static Statement? ReadFor(string functionName, List<CodeLine> lines, ref int index, int indent, List<string> problems)
    {
        CodeLine line = lines[index];
        List<Token> tokens = line.Tokens;
        int colon = FindClosingColon(tokens);
        bool isForIn = tokens.Count > 4 && tokens[1].Kind == TokenKind.Name && tokens[2].Kind == TokenKind.In && colon > 3;
        if (!isForIn) return Refuse<Statement>(problems, functionName, line.Source, "a loop is written: for name in items:");
        SyntaxNode? items = BuildExpression(functionName, line.Source, tokens, 3, colon, problems);
        if (items == null) return null;
        index++;
        List<Statement>? body = ReadNestedBlock(functionName, lines, ref index, indent, line, problems);
        if (body == null) return null;
        return new ForStatement(tokens[1].Text, items, body, line.Source);
    }

    // if c: ..., then any elif c: ..., then maybe else: ..., at the same indent
    static Statement? ReadIf(string functionName, List<CodeLine> lines, ref int index, int indent, List<string> problems)
    {
        CodeLine ifLine = lines[index];
        List<IfBranch> branches = [];
        bool isFirst = true;
        while (index < lines.Count && lines[index].Indent == indent)
        {
            CodeLine line = lines[index];
            TokenKind kind = line.Tokens[0].Kind;
            bool continuesIf = isFirst ? kind == TokenKind.If : kind is TokenKind.Elif or TokenKind.Else;
            if (!continuesIf) break;
            int colon = FindClosingColon(line.Tokens);
            if (colon < 0) return Refuse<Statement>(problems, functionName, line.Source, $"{line.Tokens[0].Text} ends with :");

            SyntaxNode? condition = null;
            bool isElse = kind == TokenKind.Else;
            if (isElse && colon != 1) return Refuse<Statement>(problems, functionName, line.Source, "else is written alone: else:");
            if (!isElse)
            {
                condition = BuildExpression(functionName, line.Source, line.Tokens, 1, colon, problems);
                if (condition == null) return null;
            }
            index++;
            List<Statement>? body = ReadNestedBlock(functionName, lines, ref index, indent, line, problems);
            if (body == null) return null;
            branches.Add(new IfBranch(condition, body));
            isFirst = false;
            if (isElse) break;
        }
        return new IfStatement(branches, ifLine.Source);
    }

    static List<Statement>? ReadNestedBlock(string functionName, List<CodeLine> lines, ref int index, int indent, CodeLine opener, List<string> problems)
    {
        bool hasNestedLine = index < lines.Count && lines[index].Indent > indent;
        if (!hasNestedLine) return Refuse<List<Statement>>(problems, functionName, opener.Source, "expects an indented block under it");
        return ReadBlock(functionName, lines, ref index, lines[index].Indent, problems);
    }

    // name = value, name: type = value, or name[index] = value
    static Statement? ReadAssignment(string functionName, CodeLine line, int equals, List<string> problems)
    {
        List<Token> tokens = line.Tokens;
        int end = tokens.Count - 1;
        if (tokens[0].Kind != TokenKind.Name) return Refuse<Statement>(problems, functionName, line.Source, "only a local name, or an item of a local list, can be assigned");
        string name = tokens[0].Text;
        SyntaxNode? value = BuildExpression(functionName, line.Source, tokens, equals + 1, end, problems);
        if (value == null) return null;

        bool isPlain = equals == 1;
        if (isPlain) return new AssignStatement(name, null, value, line.Source);
        bool isAnnotated = tokens[1].Kind == TokenKind.Colon;
        if (isAnnotated)
        {
            SyntaxNode? declaredType = BuildExpression(functionName, line.Source, tokens, 2, equals, problems);
            return declaredType == null ? null : new AssignStatement(name, declaredType, value, line.Source);
        }
        bool isItem = tokens[1].Kind == TokenKind.OpenSquareBracket && tokens[equals - 1].Kind == TokenKind.CloseSquareBracket;
        if (!isItem) return Refuse<Statement>(problems, functionName, line.Source, "only a local name, or an item of a local list, can be assigned");
        SyntaxNode? itemIndex = BuildExpression(functionName, line.Source, tokens, 2, equals - 1, problems);
        return itemIndex == null ? null : new ItemAssignStatement(name, itemIndex, value, line.Source);
    }

    // the one expression that may stand alone on a line: name.append(item)
    static Statement? ReadAppend(string functionName, CodeLine line, List<string> problems)
    {
        List<Token> tokens = line.Tokens;
        int closing = tokens.Count - 2;
        bool isAppend = tokens.Count > 5 && tokens[0].Kind == TokenKind.Name && tokens[1].Kind == TokenKind.Dot
            && tokens[2] is { Kind: TokenKind.Name, Text: AppendMethod } && tokens[3].Kind == TokenKind.OpenBracket
            && tokens[closing].Kind == TokenKind.CloseBracket;
        if (!isAppend) return Refuse<Statement>(problems, functionName, line.Source, "only name.append(item) can stand alone on a line; anything else is an assignment, a loop, an if or a return");
        SyntaxNode? item = BuildExpression(functionName, line.Source, tokens, 4, closing, problems);
        return item == null ? null : new AppendStatement(tokens[0].Text, item, line.Source);
    }

    // the tokens from start up to (not including) end, as one expression
    static SyntaxNode? BuildExpression(string functionName, SourceLine source, List<Token> tokens, int start, int end, List<string> problems)
    {
        if (start >= end) return Refuse<SyntaxNode>(problems, functionName, source, "expects an expression here");
        List<Token> part = tokens.GetRange(start, end - start);
        part.Add(new Token(TokenKind.End, "", tokens[end].Position));
        List<string> readingProblems = [];
        SyntaxNode? tree = SyntaxTreeBuilder.BuildTree(part, readingProblems);
        if (tree == null) problems.Add($"{FormulaNames.WriteStatementPath(functionName, source)}: \"{source.Text}\" {string.Join("; ", readingProblems)}");
        return tree;
    }

    // the first token of one of these kinds outside every bracket, from start. the End token's index when there is none
    static int FindAtTopLevel(List<Token> tokens, int start, params TokenKind[] kinds)
    {
        int depth = 0;
        for (int position = start; position < tokens.Count; position++)
        {
            TokenKind kind = tokens[position].Kind;
            if (depth == 0 && kinds.Contains(kind)) return position;
            if (kind is TokenKind.OpenBracket or TokenKind.OpenSquareBracket) depth++;
            if (kind is TokenKind.CloseBracket or TokenKind.CloseSquareBracket) depth--;
        }
        return tokens.Count - 1;
    }

    // the : that ends a def, for, if, elif or else line, just before End. -1 when the line does not end with one
    static int FindClosingColon(List<Token> tokens)
    {
        int last = tokens.Count - 2;
        bool endsWithColon = last >= 0 && tokens[last].Kind == TokenKind.Colon;
        return endsWithColon ? last : -1;
    }

    // always null, so a failing step can return it directly
    static T? Refuse<T>(List<string> problems, string functionName, SourceLine? source, string reason) where T : class
    {
        string place = source == null ? FormulaNames.WriteFunctionPath(functionName) : $"{FormulaNames.WriteStatementPath(functionName, source)}: \"{source.Text}\"";
        problems.Add($"{place}: {reason}");
        return null;
    }

    static ScenarioFunction? Refuse(List<string> problems, string functionName, SourceLine? source, string reason)
    {
        return Refuse<ScenarioFunction>(problems, functionName, source, reason);
    }

    static (List<FunctionParameter>, SyntaxNode)? RefuseHeader(List<string> problems, string functionName, CodeLine header, string reason)
    {
        Refuse<ScenarioFunction>(problems, functionName, header.Source, reason);
        return null;
    }
}
