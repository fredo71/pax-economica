// turns a name written in a formula into what it means: the path of a value, or a built-in. the evaluator and
// the type checker both use this, so a name always means the same thing in both
public static class FormulaNames
{
    const string PreviousBase = "prev.base";
    const string PreviousEffective = "prev.effective";
    const string PreviousName = "prev";
    const string ListTypeName = "list";

    // built-in functions, looked up before any value of the same name. a reducer turns a list into one answer
    public const string LengthFunction = "len";
    public const string SumFunction = "sum";
    public const string AverageFunction = "avg";
    public const string MinimumFunction = "min";
    public const string MaximumFunction = "max";
    public const string AnyFunction = "any";
    public const string AllFunction = "all";
    public static readonly HashSet<string> NumberReducers = [SumFunction, AverageFunction, MinimumFunction, MaximumFunction];
    public static readonly HashSet<string> BooleanReducers = [AnyFunction, AllFunction];

    // functions of numbers (§2 selection). min and max are here too when given two numbers or more: min(a, b)
    public const string AbsoluteFunction = "abs";
    public const string SignFunction = "sign";
    public const string RoundFunction = "round";
    public const string IntegerFunction = "int";
    public const string ClampFunction = "clamp";
    public static readonly HashSet<string> NumberFunctions = [AbsoluteFunction, SignFunction, RoundFunction, IntegerFunction, ClampFunction];

    // chance (§2), Python's names and meanings: random() in [0, 1), uniform(a, b), randint(a, b), choice(xs)
    public const string RandomFunction = "random";
    public const string UniformFunction = "uniform";
    public const string RandomIntegerFunction = "randint";
    public const string ChoiceFunction = "choice";
    public static readonly HashSet<string> ChanceFunctions = [RandomFunction, UniformFunction, RandomIntegerFunction, ChoiceFunction];

    // hasattr(p, "institution_x.value"): does the holder itself carry it (§2 presence). flatten(xs): a list of lists as one
    public const string HasAttributeFunction = "hasattr";
    public const string FlattenFunction = "flatten";

    // min(a, b) compares numbers; min(xs) reduces a list
    public static bool IsNumberFunctionCall(CallNode call)
    {
        if (call.Function is not NameNode function) return false;
        bool isMinimumOrMaximum = function.Name is MinimumFunction or MaximumFunction;
        bool comparesNumbers = isMinimumOrMaximum && call.Arguments.Count >= 2;
        return comparesNumbers || NumberFunctions.Contains(function.Name);
    }

    // the one named argument: max(xs, key=lambda p: ...) chooses an item of xs
    public const string KeyArgument = "key";

    // a name a comprehension or a lambda may not give its item, since it would hide what the name already means
    static readonly HashSet<string> ReservedNames =
    [
        GameState.ProvincesPathRoot, GameState.ActorsPathRoot, GameState.EntitiesPathRoot, GameState.WorldPathRoot, PreviousName, ListTypeName,
        LengthFunction, SumFunction, AverageFunction, MinimumFunction, MaximumFunction, AnyFunction, AllFunction,
        AbsoluteFunction, SignFunction, RoundFunction, IntegerFunction, ClampFunction,
        RandomFunction, UniformFunction, RandomIntegerFunction, ChoiceFunction,
        HasAttributeFunction, FlattenFunction, RangeFunction,
    ];

    public static bool IsReservedName(string name)
    {
        return ReservedNames.Contains(name);
    }

    // for i in range(n), only inside a function: the ints from 0 to n - 1, or from a to b - 1 with range(a, b)
    public const string RangeFunction = "range";

    // what a function's statement is checked and run as: a value sitting on no holder, so its names start from the
    // roots or its locals, never from a sibling, @Kind or prev.base. its path and text are what a problem names
    public const string FunctionsPathRoot = "functions";

    public static Value CreateStatementValue(string functionName, SourceLine source)
    {
        const string AnyNumberType = "float";
        Value statement = new(functionName, AnyNumberType, source.Text, new NumberResult(0));
        statement.Path = WriteStatementPath(functionName, source);
        return statement;
    }

    // functions.next_step line 7. a statement's problems and its draws of chance both use it, so changing it moves
    // every seeded draw inside functions
    public static string WriteStatementPath(string functionName, SourceLine source)
    {
        return $"{WriteFunctionPath(functionName)} line {source.Number}";
    }

    // functions.next_step: where a problem of the whole function is reported
    public static string WriteFunctionPath(string functionName)
    {
        return $"{FunctionsPathRoot}.{functionName}";
    }

    // list[float](...): a call on list[...], so a list's type is written where the list is made (engineSpec.md §2)
    public static bool IsTypedListCall(CallNode call)
    {
        return call.Function is IndexNode { Target: NameNode { Name: ListTypeName } };
    }

    // @Kind: the nearest holder of that kind containing the value, read from the value's own path
    public const string ProvinceKind = "Province";
    public const string ActorKind = "Actor";
    public const string EntityKind = "Entity";

    // @Province on provinces.be_vwv.institution_x.v gives be_vwv; @Actor on actors.bel... (an entity filed under an actor
    // included) gives bel; @Entity on actors.bel.entities.army_1... gives bel.army_1. null when the value sits on no
    // holder of that kind, or the kind is not supported yet
    public static Result? FindNearestHolder(string holderKind, Value value)
    {
        string[] steps = value.Path.Split('.');
        string root = steps[0];
        bool isOnProvince = holderKind == ProvinceKind && root == GameState.ProvincesPathRoot;
        if (isOnProvince) return new ProvinceResult(steps[1]);
        bool isOnActor = holderKind == ActorKind && root == GameState.ActorsPathRoot;
        if (isOnActor) return new ActorResult(steps[1]);
        bool isOnEntity = holderKind == EntityKind && root == GameState.ActorsPathRoot && steps.Length > 3 && steps[2] == Actor.EntitiesStep;
        if (isOnEntity) return new EntityResult($"{steps[1]}.{steps[3]}");
        return null;
    }

    // the engine's own fields, read in one step: a province's or an entity's owner, an entity's location (§6, §10.2)
    public const string OwnerField = "owner";
    public const string LocationField = "location";

    // p.owner, e.location, prev.base.owner, provinces.be_vwv.owner: the part before the field, and the field. it is a
    // field when that part is complete on its own (not a member at all, or a chain that is a path); when it is
    // p.institution_x, the node is p.institution_x.owner, a step through a ref (FindRefStep). decided by the writing
    // alone, so the evaluator makes the same choice as the type check without knowing types. null when it is no field
    public static FieldStep? FindFieldStep(SyntaxNode node, GameState gameState, Value value)
    {
        if (node is not MemberNode { MemberName: OwnerField or LocationField } field) return null;
        FieldStep step = new(field.Target, field.MemberName);
        if (field.Target is not MemberNode) return step;
        string? targetPath = FindPath(field.Target, value);
        if (targetPath == null) return null;
        bool isProvince = gameState.FindProvinceId(targetPath) != null;
        bool isActor = gameState.FindActorTag(targetPath) != null;
        bool isEntity = gameState.FindEntityId(targetPath) != null;
        bool isValue = gameState.FindValue(targetPath) != null;
        return isProvince || isActor || isEntity || isValue ? step : null;
    }

    // prev.base.institution_geography.neighbors: something that gives a province, an actor or an entity, then an institution and a value
    // to read on it. null when the node has not that shape. only tried once the whole chain failed as a path
    public static RefStep? FindRefStep(SyntaxNode node)
    {
        if (node is not MemberNode { Target: MemberNode institutionStep } valueStep) return null;
        return new RefStep(institutionStep.Target, institutionStep.MemberName, valueStep.MemberName);
    }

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

// Holder is the part that gives a province, an actor or an entity; InstitutionName and ValueName are read on it
public record RefStep(SyntaxNode Holder, string InstitutionName, string ValueName);

// Holder is the part that gives a province or an entity; FieldName is owner or location
public record FieldStep(SyntaxNode Holder, string FieldName);
