// what evaluating a formula, or one part of it, gives. where a Result? is null, a problem was printed instead
public abstract record Result;

public record NumberResult(double Figure) : Result;

public record BooleanResult(bool IsTrue) : Result;

// a string as the document wrote it. a value declared ref(province) turns it into a ProvinceResult when it is built
public record TextResult(string Text) : Result;

public record ProvinceResult(string ProvinceId) : Result;

// a record compares Items by reference, not by content: two lists holding the same results are not ==
public record ListResult(IReadOnlyList<Result> Items) : Result;
