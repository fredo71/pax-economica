using System.Globalization;

// turns a formula's tokens into its tree. one function per priority level, loosest first: each asks the
// next tighter level for its operands, so tighter operators end up deeper in the tree (engineSpec.md §2).
// a problem is printed where it is found, and null is returned up through every level
public static class SyntaxTreeBuilder
{
    static readonly HashSet<TokenKind> SumOperators = [TokenKind.Plus, TokenKind.Minus];

    static readonly HashSet<TokenKind> ProductOperators = [TokenKind.Multiply, TokenKind.Divide, TokenKind.FloorDivide, TokenKind.Remainder];

    static readonly Dictionary<TokenKind, ComparisonOperator> ComparisonOperators = new()
    {
        [TokenKind.Less] = ComparisonOperator.Less,
        [TokenKind.Greater] = ComparisonOperator.Greater,
        [TokenKind.LessOrEqual] = ComparisonOperator.LessOrEqual,
        [TokenKind.GreaterOrEqual] = ComparisonOperator.GreaterOrEqual,
        [TokenKind.Equal] = ComparisonOperator.Equal,
        [TokenKind.NotEqual] = ComparisonOperator.NotEqual,
        [TokenKind.In] = ComparisonOperator.In,
    };

    // null when the formula cannot be cut into tokens, or its tokens do not form one formula
    public static SyntaxNode? BuildTree(string formula)
    {
        List<Token>? tokens = TokenReader.ReadTokens(formula);
        if (tokens == null) return null;
        return BuildTree(tokens);
    }

    // tokens already cut, ending with an End token: a function statement hands over the part of its line that is an
    // expression (after return, between if and :). null when they do not form one expression
    public static SyntaxNode? BuildTree(List<Token> tokens)
    {
        int position = 0;
        SyntaxNode? tree = ReadExpression(tokens, ref position);
        if (tree == null) return null;
        Token next = tokens[position];
        bool reachedEnd = next.Kind == TokenKind.End;
        return reachedEnd ? tree : ReportProblem(next, "expected the end of the formula");
    }

    static SyntaxNode? ReadExpression(List<Token> tokens, ref int position)
    {
        bool isLambda = tokens[position].Kind == TokenKind.Lambda;
        return isLambda ? ReadLambda(tokens, ref position) : ReadConditional(tokens, ref position);
    }

    // lambda p: body
    static SyntaxNode? ReadLambda(List<Token> tokens, ref int position)
    {
        Token lambdaToken = tokens[position];
        position++;
        Token? parameter = TakeRequired(tokens, ref position, TokenKind.Name, "the lambda's parameter name");
        if (parameter == null) return null;
        Token? colon = TakeRequired(tokens, ref position, TokenKind.Colon, ": after the lambda's parameter");
        if (colon == null) return null;
        SyntaxNode? body = ReadExpression(tokens, ref position);
        if (body == null) return null;
        return new LambdaNode(parameter.Text, body, lambdaToken.Position);
    }

    // whenTrue if condition else whenFalse
    static SyntaxNode? ReadConditional(List<Token> tokens, ref int position)
    {
        SyntaxNode? whenTrue = ReadOr(tokens, ref position);
        if (whenTrue == null) return null;
        Token ifToken = tokens[position];
        bool isConditional = ifToken.Kind == TokenKind.If;
        if (!isConditional) return whenTrue;

        position++;
        SyntaxNode? condition = ReadOr(tokens, ref position);
        if (condition == null) return null;
        Token? elseToken = TakeRequired(tokens, ref position, TokenKind.Else, "else");
        if (elseToken == null) return null;
        SyntaxNode? whenFalse = ReadExpression(tokens, ref position);
        if (whenFalse == null) return null;
        return new ConditionalNode(whenTrue, condition, whenFalse, ifToken.Position);
    }

    static SyntaxNode? ReadOr(List<Token> tokens, ref int position)
    {
        SyntaxNode? left = ReadAnd(tokens, ref position);
        if (left == null) return null;
        while (tokens[position].Kind == TokenKind.Or)
        {
            Token operatorToken = tokens[position];
            position++;
            SyntaxNode? right = ReadAnd(tokens, ref position);
            if (right == null) return null;
            left = new BinaryNode(TokenKind.Or, left, right, operatorToken.Position);
        }
        return left;
    }

    static SyntaxNode? ReadAnd(List<Token> tokens, ref int position)
    {
        SyntaxNode? left = ReadNot(tokens, ref position);
        if (left == null) return null;
        while (tokens[position].Kind == TokenKind.And)
        {
            Token operatorToken = tokens[position];
            position++;
            SyntaxNode? right = ReadNot(tokens, ref position);
            if (right == null) return null;
            left = new BinaryNode(TokenKind.And, left, right, operatorToken.Position);
        }
        return left;
    }

    static SyntaxNode? ReadNot(List<Token> tokens, ref int position)
    {
        Token notToken = tokens[position];
        bool isNot = notToken.Kind == TokenKind.Not;
        if (!isNot) return ReadComparison(tokens, ref position);

        position++;
        SyntaxNode? operand = ReadNot(tokens, ref position);
        if (operand == null) return null;
        return new UnaryNode(TokenKind.Not, operand, notToken.Position);
    }

    // a chain, as in Python: 0 < x < 10. a plain sum with no comparison comes back as it is
    static SyntaxNode? ReadComparison(List<Token> tokens, ref int position)
    {
        SyntaxNode? first = ReadSum(tokens, ref position);
        if (first == null) return null;
        List<SyntaxNode> operands = [first];
        List<ComparisonOperator> operators = [];
        int firstOperatorPosition = tokens[position].Position;

        ComparisonOperator? comparison = TakeComparisonOperator(tokens, ref position);
        while (comparison != null)
        {
            SyntaxNode? operand = ReadSum(tokens, ref position);
            if (operand == null) return null;
            operators.Add(comparison.Value);
            operands.Add(operand);
            comparison = TakeComparisonOperator(tokens, ref position);
        }

        bool isComparison = operators.Count > 0;
        if (!isComparison) return first;
        return new ComparisonNode(operands, operators, firstOperatorPosition);
    }

    // "not in" is two tokens. a "not" without "in" after it is not a comparison and is left where it is
    static ComparisonOperator? TakeComparisonOperator(List<Token> tokens, ref int position)
    {
        TokenKind next = tokens[position].Kind;
        bool isNotIn = next == TokenKind.Not && tokens[position + 1].Kind == TokenKind.In;
        if (isNotIn)
        {
            position += 2;
            return ComparisonOperator.NotIn;
        }

        bool isComparison = ComparisonOperators.TryGetValue(next, out ComparisonOperator comparison);
        if (!isComparison) return null;
        position++;
        return comparison;
    }

    static SyntaxNode? ReadSum(List<Token> tokens, ref int position)
    {
        SyntaxNode? left = ReadProduct(tokens, ref position);
        if (left == null) return null;
        while (SumOperators.Contains(tokens[position].Kind))
        {
            Token operatorToken = tokens[position];
            position++;
            SyntaxNode? right = ReadProduct(tokens, ref position);
            if (right == null) return null;
            left = new BinaryNode(operatorToken.Kind, left, right, operatorToken.Position);
        }
        return left;
    }

    static SyntaxNode? ReadProduct(List<Token> tokens, ref int position)
    {
        SyntaxNode? left = ReadNegation(tokens, ref position);
        if (left == null) return null;
        while (ProductOperators.Contains(tokens[position].Kind))
        {
            Token operatorToken = tokens[position];
            position++;
            SyntaxNode? right = ReadNegation(tokens, ref position);
            if (right == null) return null;
            left = new BinaryNode(operatorToken.Kind, left, right, operatorToken.Position);
        }
        return left;
    }

    // -x. its operand is read at this same level, so - - x works, and -2 ** 2 is -(2 ** 2) as in Python
    static SyntaxNode? ReadNegation(List<Token> tokens, ref int position)
    {
        Token minusToken = tokens[position];
        bool isNegation = minusToken.Kind == TokenKind.Minus;
        if (!isNegation) return ReadPower(tokens, ref position);

        position++;
        SyntaxNode? operand = ReadNegation(tokens, ref position);
        if (operand == null) return null;
        return new UnaryNode(TokenKind.Minus, operand, minusToken.Position);
    }

    // the exponent is read at the negation level, so 2 ** -1 works and 2 ** 3 ** 2 is 2 ** (3 ** 2), as in Python
    static SyntaxNode? ReadPower(List<Token> tokens, ref int position)
    {
        SyntaxNode? raised = ReadSuffixes(tokens, ref position);
        if (raised == null) return null;
        Token powerToken = tokens[position];
        bool isPower = powerToken.Kind == TokenKind.Power;
        if (!isPower) return raised;

        position++;
        SyntaxNode? exponent = ReadNegation(tokens, ref position);
        if (exponent == null) return null;
        return new BinaryNode(TokenKind.Power, raised, exponent, powerToken.Position);
    }

    // a value followed by any number of calls f(...), indexes xs[i] and steps down .name, read left to right
    static SyntaxNode? ReadSuffixes(List<Token> tokens, ref int position)
    {
        SyntaxNode? target = ReadAtom(tokens, ref position);
        while (target != null)
        {
            TokenKind next = tokens[position].Kind;
            if (next == TokenKind.OpenBracket) target = ReadCall(target, tokens, ref position);
            else if (next == TokenKind.OpenSquareBracket) target = ReadIndex(target, tokens, ref position);
            else if (next == TokenKind.Dot) target = ReadMember(target, tokens, ref position);
            else break;
        }
        return target;
    }

    // f(a, b, key=c), or f(x for x in xs)
    static SyntaxNode? ReadCall(SyntaxNode function, List<Token> tokens, ref int position)
    {
        position++;
        List<SyntaxNode> arguments = [];
        Dictionary<string, SyntaxNode> namedArguments = [];
        bool hasNoArguments = TryTake(tokens, ref position, TokenKind.CloseBracket);
        if (hasNoArguments) return new CallNode(function, arguments, namedArguments, function.Position);

        do
        {
            bool isNamed = tokens[position].Kind == TokenKind.Name && tokens[position + 1].Kind == TokenKind.NamedArgumentEquals;
            if (isNamed)
            {
                string argumentName = tokens[position].Text;
                position += 2;
                SyntaxNode? namedValue = ReadExpression(tokens, ref position);
                if (namedValue == null) return null;
                namedArguments[argumentName] = namedValue;
            }
            else
            {
                SyntaxNode? argument = ReadExpressionOrComprehension(tokens, ref position);
                if (argument == null) return null;
                arguments.Add(argument);
            }
        }
        while (TryTake(tokens, ref position, TokenKind.Comma));

        Token? closing = TakeRequired(tokens, ref position, TokenKind.CloseBracket, ") to close the call");
        if (closing == null) return null;
        return new CallNode(function, arguments, namedArguments, function.Position);
    }

    static SyntaxNode? ReadIndex(SyntaxNode target, List<Token> tokens, ref int position)
    {
        Token openToken = tokens[position];
        position++;
        SyntaxNode? index = ReadExpression(tokens, ref position);
        if (index == null) return null;
        Token? closing = TakeRequired(tokens, ref position, TokenKind.CloseSquareBracket, "] to close the index");
        if (closing == null) return null;
        return new IndexNode(target, index, openToken.Position);
    }

    static SyntaxNode? ReadMember(SyntaxNode target, List<Token> tokens, ref int position)
    {
        position++;
        Token? member = TakeRequired(tokens, ref position, TokenKind.Name, "a name after .");
        if (member == null) return null;
        return new MemberNode(target, member.Text, member.Position);
    }

    static SyntaxNode? ReadAtom(List<Token> tokens, ref int position)
    {
        Token token = tokens[position];
        if (token.Kind == TokenKind.OpenBracket) return ReadBracketed(tokens, ref position);
        if (token.Kind == TokenKind.OpenSquareBracket) return ReadList(tokens, ref position);

        SyntaxNode? leaf = BuildLeaf(token);
        if (leaf == null) return ReportProblem(token, "expected a value");
        position++;
        return leaf;
    }

    // a token that is a whole value on its own, or null when it is not one.
    // TokenReader only makes a Number from digits and one decimal point, so the parse cannot fail
    static SyntaxNode? BuildLeaf(Token token) => token.Kind switch
    {
        TokenKind.Number => new NumberNode(double.Parse(token.Text, CultureInfo.InvariantCulture), !token.Text.Contains('.'), token.Position),
        TokenKind.Text => new TextNode(token.Text, token.Position),
        TokenKind.True => new BooleanNode(true, token.Position),
        TokenKind.False => new BooleanNode(false, token.Position),
        TokenKind.None => new NoneNode(token.Position),
        TokenKind.Name => new NameNode(token.Text, token.Position),
        TokenKind.NearestHolder => new NearestHolderNode(token.Text, token.Position),
        _ => null,
    };

    // (expression), or (x for x in xs)
    static SyntaxNode? ReadBracketed(List<Token> tokens, ref int position)
    {
        position++;
        SyntaxNode? inside = ReadExpressionOrComprehension(tokens, ref position);
        if (inside == null) return null;
        Token? closing = TakeRequired(tokens, ref position, TokenKind.CloseBracket, ")");
        if (closing == null) return null;
        return inside;
    }

    // [a, b, c], [], or [x for x in xs]
    static SyntaxNode? ReadList(List<Token> tokens, ref int position)
    {
        Token openToken = tokens[position];
        position++;
        List<SyntaxNode> items = [];
        bool isEmpty = TryTake(tokens, ref position, TokenKind.CloseSquareBracket);
        if (isEmpty) return new ListNode(items, openToken.Position);

        SyntaxNode? first = ReadExpressionOrComprehension(tokens, ref position);
        if (first == null) return null;
        bool isComprehension = first is ComprehensionNode;
        if (isComprehension)
        {
            Token? closingComprehension = TakeRequired(tokens, ref position, TokenKind.CloseSquareBracket, "] to close the list");
            return closingComprehension == null ? null : first;
        }

        items.Add(first);
        while (TryTake(tokens, ref position, TokenKind.Comma))
        {
            SyntaxNode? item = ReadExpression(tokens, ref position);
            if (item == null) return null;
            items.Add(item);
        }
        Token? closing = TakeRequired(tokens, ref position, TokenKind.CloseSquareBracket, "] to close the list");
        if (closing == null) return null;
        return new ListNode(items, openToken.Position);
    }

    // a comprehension is only allowed where brackets enclose it: f(...), (...) and [...]
    static SyntaxNode? ReadExpressionOrComprehension(List<Token> tokens, ref int position)
    {
        SyntaxNode? result = ReadExpression(tokens, ref position);
        if (result == null) return null;
        bool isComprehension = tokens[position].Kind == TokenKind.For;
        if (!isComprehension) return result;
        return ReadComprehension(result, tokens, ref position);
    }

    // result for names in source if filter. source and filter are read at the "or" level,
    // so the "if" after the source starts the filter instead of being taken for a conditional
    static SyntaxNode? ReadComprehension(SyntaxNode result, List<Token> tokens, ref int position)
    {
        Token forToken = tokens[position];
        position++;
        List<string> variableNames = [];
        do
        {
            Token? variable = TakeRequired(tokens, ref position, TokenKind.Name, "a name after for");
            if (variable == null) return null;
            variableNames.Add(variable.Text);
        }
        while (TryTake(tokens, ref position, TokenKind.Comma));

        Token? inToken = TakeRequired(tokens, ref position, TokenKind.In, "in");
        if (inToken == null) return null;
        SyntaxNode? source = ReadOr(tokens, ref position);
        if (source == null) return null;

        SyntaxNode? filter = null;
        bool hasFilter = TryTake(tokens, ref position, TokenKind.If);
        if (hasFilter)
        {
            filter = ReadOr(tokens, ref position);
            if (filter == null) return null;
        }
        return new ComprehensionNode(result, variableNames, source, filter, forToken.Position);
    }

    static bool TryTake(List<Token> tokens, ref int position, TokenKind kind)
    {
        bool isExpected = tokens[position].Kind == kind;
        if (isExpected) position++;
        return isExpected;
    }

    // null when the next token is not of that kind; the problem is printed
    static Token? TakeRequired(List<Token> tokens, ref int position, TokenKind kind, string expected)
    {
        Token next = tokens[position];
        bool isExpected = next.Kind == kind;
        if (!isExpected)
        {
            ReportProblem(next, $"expected {expected}");
            return null;
        }
        position++;
        return next;
    }

    // always returns null, so a failing step can return this directly
    static SyntaxNode? ReportProblem(Token found, string reason)
    {
        bool foundEnd = found.Kind == TokenKind.End;
        string foundText = foundEnd ? "the end of the formula" : $"\"{found.Text}\"";
        Console.WriteLine($"cannot build the formula at {found.Position}: {reason}, found {foundText}");
        return null;
    }
}
