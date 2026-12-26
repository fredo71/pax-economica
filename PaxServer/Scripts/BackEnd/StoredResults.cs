using static GameStateChecks;

// gives a stored result the meaning its value's declared Type says it has. it never looks anything up:
// whether a stored province exists is checked by GameState, which sees every province.
// every function here throws JsonException when the result does not fit, which refuses the document
public static class StoredResults
{
    // a type that is not supported yet is left alone, since the type check reports it with the formula
    public static Result ConvertToDeclaredType(Result stored, string declaredType, string displayName)
    {
        FormulaType? declared = FormulaTypeChecker.ReadDeclaredType(declaredType);
        if (declared == null) return stored;
        return ConvertToType(stored, declared, displayName);
    }

    static Result ConvertToType(Result stored, FormulaType declared, string displayName)
    {
        if (declared is FloatType)
        {
            Require(stored is NumberResult, $"calculated value of {displayName} holds {stored}, which is not a number");
            RequireFinite(stored, displayName);
            return stored;
        }
        if (declared is IntegerType)
        {
            bool isWhole = stored is NumberResult number && Math.Floor(number.Figure) == number.Figure;
            Require(isWhole, $"calculated value of {displayName} holds {stored}, which is not a whole number");
            RequireFinite(stored, displayName);
            return stored;
        }
        if (declared is BooleanType)
        {
            Require(stored is BooleanResult, $"calculated value of {displayName} holds {stored}, which is not true or false");
            return stored;
        }
        if (declared is TextType)
        {
            Require(stored is TextResult, $"calculated value of {displayName} holds {stored}, which is not a str");
            return stored;
        }
        if (declared is ProvinceType) return ConvertToProvince(stored, displayName);
        if (declared is ActorType) return ConvertToActor(stored, displayName);
        if (declared is EntityType) return ConvertToEntity(stored, displayName);
        if (declared is ListType list) return ConvertToList(stored, list.Element, displayName);
        throw new InvalidOperationException($"{declared} is a declared type with no stored form yet");
    }

    // 1e999 in the document reads as infinity, which could not be written back
    static void RequireFinite(Result stored, string displayName)
    {
        double figure = ((NumberResult)stored).Figure;
        Require(IsFiniteFigure(figure), $"calculated value of {displayName} must be a finite number");
    }

    // a ProvinceResult arrives here when a value is built in code rather than read
    static Result ConvertToProvince(Result stored, string displayName)
    {
        if (stored is TextResult provinceId) return new ProvinceResult(provinceId.Text);
        Require(stored is ProvinceResult, $"calculated value of {displayName} holds {stored}, which is not a province id");
        return stored;
    }

    // an ActorResult arrives here when a value is built in code rather than read
    static Result ConvertToActor(Result stored, string displayName)
    {
        if (stored is TextResult actorTag) return new ActorResult(actorTag.Text);
        Require(stored is ActorResult, $"calculated value of {displayName} holds {stored}, which is not an actor tag");
        return stored;
    }

    // an EntityResult arrives here when a value is built in code rather than read
    static Result ConvertToEntity(Result stored, string displayName)
    {
        if (stored is TextResult entityId) return new EntityResult(entityId.Text);
        Require(stored is EntityResult, $"calculated value of {displayName} holds {stored}, which is not an entity id");
        return stored;
    }

    // each item is converted with the element type, so a list of lists works the same way.
    // a ListResult arrives here when a value is built in code rather than read
    static ListResult ConvertToList(Result stored, FormulaType element, string displayName)
    {
        if (stored is ListResult built)
        {
            Require(built.Element == element, $"calculated value of {displayName} is a list of {built.Element}, not of {element}");
            return built;
        }

        Require(stored is JsonArrayResult, $"calculated value of {displayName} holds {stored}, which is not a list");
        List<Result> convertedItems = [];
        foreach (Result item in ((JsonArrayResult)stored).Items)
        {
            Result convertedItem = ConvertToType(item, element, displayName);
            convertedItems.Add(convertedItem);
        }
        return new ListResult(element, convertedItems);
    }
}
