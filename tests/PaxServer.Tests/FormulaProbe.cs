using System.Globalization;

// checks one formula, as a value of a given type on the small world's Flemish economy, then evaluates it
public static class FormulaProbe
{
    // on a province, so @Province and @Province.owner have something to find
    const string ProbePath = "provinces.be_vwv.institution_economy_province.probe";

    // fails the test, listing the problems, when the type check refuses the formula
    public static string RequireAnswer(GameState world, string type, string formula)
    {
        Value probe = CreateProbe(type, formula);
        List<string> problems = FormulaTypeChecker.CheckFormula(probe, world);
        bool isRefused = problems.Count > 0;
        if (isRefused) Assert.Fail($"{formula} was refused: {string.Join(" | ", problems)}");
        Result answer = FormulaEvaluator.Evaluate(world, probe);
        return DescribeResult(answer);
    }

    // every problem the type check finds, joined; empty when the formula is accepted
    public static string FindProblems(GameState world, string type, string formula)
    {
        Value probe = CreateProbe(type, formula);
        List<string> problems = FormulaTypeChecker.CheckFormula(probe, world);
        return string.Join(" | ", problems);
    }

    static Value CreateProbe(string type, string formula)
    {
        FormulaType? declared = FormulaTypeChecker.ReadDeclaredType(type);
        if (declared == null) throw new ArgumentException($"{type} is not a type the probe can declare");
        Result stored = FormulaEvaluator.FindDefault(declared);
        return new Value("probe", type, formula, stored) { Path = ProbePath };
    }

    // as text, so two lists with the same items read the same: a ListResult compares its items by reference
    public static string DescribeResult(Result result)
    {
        if (result is NumberResult number) return number.Figure.ToString(CultureInfo.InvariantCulture);
        if (result is BooleanResult boolean) return boolean.IsTrue.ToString();
        if (result is ProvinceResult province) return province.ProvinceId;
        if (result is ActorResult actor) return actor.ActorTag;
        if (result is EntityResult entity) return entity.EntityId;
        if (result is TextResult text) return $"\"{text.Text}\"";
        if (result is ListResult list)
        {
            IEnumerable<string> items = list.Items.Select(DescribeResult);
            return $"[{string.Join(", ", items)}]";
        }
        throw new ArgumentException($"{result} is a result the probe cannot describe yet");
    }
}
