using static GameStateChecks;

// gives a stored result the meaning its value's declared Type says it has. it never looks anything up:
// whether a stored province exists is checked by GameState, which sees every province
public static class StoredResults
{
    // throws JsonException when the result does not fit the type, which refuses the document.
    // a type that is not supported yet is left alone, since the type check reports it with the formula
    public static Result ConvertToDeclaredType(Result stored, string declaredType, string displayName)
    {
        FormulaType? declared = FormulaTypeChecker.ReadDeclaredType(declaredType);
        if (declared == null) return stored;

        if (declared is ProvinceType && stored is TextResult provinceId) return new ProvinceResult(provinceId.Text);

        bool fits = IsOfDeclaredType(stored, declared);
        Require(fits, $"calculated value of {displayName} is {stored}, which does not fit type \"{declaredType}\"");
        return stored;
    }

    // a ProvinceResult arrives here when a value is built in code rather than read
    static bool IsOfDeclaredType(Result stored, FormulaType declared)
    {
        if (declared is NumberType) return stored is NumberResult;
        if (declared is BooleanType) return stored is BooleanResult;
        if (declared is ProvinceType) return stored is ProvinceResult;
        throw new InvalidOperationException($"{declared} is a declared type with no stored form yet");
    }
}
