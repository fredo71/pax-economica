// what evaluating a formula, or one part of it, gives. where a Result? is null, a problem was printed instead
public abstract record Result;

public record NumberResult(double Figure) : Result;

public record BooleanResult(bool IsTrue) : Result;
