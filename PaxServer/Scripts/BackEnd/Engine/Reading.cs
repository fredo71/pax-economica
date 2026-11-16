// what evaluating a formula, or one part of it, gives. where a Reading? is null, a problem was printed instead
public abstract record Reading;

public record NumberReading(double Figure) : Reading;

public record BooleanReading(bool IsTrue) : Reading;
