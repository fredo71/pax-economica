// turns a name written in a formula into the path of the value it means. the evaluator and the
// type checker both use this, so a name always finds the same value in both
public static class FormulaNames
{
    const string PreviousBase = "prev.base";
    const string PreviousEffective = "prev.effective";

    // value is the one the formula belongs to. null when the node is not a plain name or names joined by dots
    public static string? FindPath(SyntaxNode node, Value value)
    {
        string? name = JoinName(node);
        if (name == null) return null;
        return ResolvePath(name, value);
    }

    // null when the chain does not start with a plain name, as in @Province.gdp or f(x).gdp
    static string? JoinName(SyntaxNode node)
    {
        if (node is NameNode plain) return plain.Name;
        if (node is not MemberNode member) return null;
        string? targetName = JoinName(member.Target);
        if (targetName == null) return null;
        return $"{targetName}.{member.MemberName}";
    }

    // §4: prev.effective equals prev.base until modifiers exist
    static string ResolvePath(string name, Value value)
    {
        bool isOwnFigure = name == PreviousBase || name == PreviousEffective;
        if (isOwnFigure) return value.Path;

        bool isFullPath = name.Contains('.');
        if (isFullPath) return name;

        string institutionPath = value.Path[..value.Path.LastIndexOf('.')];
        return $"{institutionPath}.{name}";
    }
}
