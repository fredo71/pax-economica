// a function a scenario writes in Python (engineSpec.md §2, Functions), read from the document's top-level Functions
// block: def name(parameter: type, ...) -> type: followed by its statements. types are kept as the tree of their
// spelling (ref(province), list[int]) and read with FormulaTypeChecker.ReadWrittenType, as in list[T](...)
public record ScenarioFunction(string Name, IReadOnlyList<FunctionParameter> Parameters, SyntaxNode ResultType, IReadOnlyList<Statement> Body);

public record FunctionParameter(string Name, SyntaxNode Type);

// the line a statement was read from, counted from 1, and its text: what a problem names
public record SourceLine(int Number, string Text);

// one record per kind of statement. a statement's fields are its parts, so a for loop cannot exist without its body
public abstract record Statement(SourceLine Source);

// name = value, or name: type = value
public record AssignStatement(string Name, SyntaxNode? DeclaredType, SyntaxNode Value, SourceLine Source) : Statement(Source);

// name[index] = value
public record ItemAssignStatement(string ListName, SyntaxNode Index, SyntaxNode Value, SourceLine Source) : Statement(Source);

// name.append(item)
public record AppendStatement(string ListName, SyntaxNode Item, SourceLine Source) : Statement(Source);

public record ReturnStatement(SyntaxNode Value, SourceLine Source) : Statement(Source);

// for name in items: body. Items is a list, or range(n) / range(a, b)
public record ForStatement(string VariableName, SyntaxNode Items, IReadOnlyList<Statement> Body, SourceLine Source) : Statement(Source);

// if, then any elif, then maybe else: one branch each, Condition null for the else
public record IfStatement(IReadOnlyList<IfBranch> Branches, SourceLine Source) : Statement(Source);

public record IfBranch(SyntaxNode? Condition, IReadOnlyList<Statement> Body);

public record BreakStatement(SourceLine Source) : Statement(Source);

public record ContinueStatement(SourceLine Source) : Statement(Source);
