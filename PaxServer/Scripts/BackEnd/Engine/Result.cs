// what evaluating a formula, or one part of it, gives
public abstract record Result;

public record NumberResult(double Figure) : Result;

public record BooleanResult(bool IsTrue) : Result;

// a string as the document wrote it. a value declared ref(province) turns it into a ProvinceResult when it is built
public record TextResult(string Text) : Result;

public record ProvinceResult(string ProvinceId) : Result;

public record ActorResult(string ActorTag) : Result;

// EntityId is the owner's tag, then the id within it: bel.army_1
public record EntityResult(string EntityId) : Result;

// an array as the document wrote it: what its items mean is said by the value's declared type, which turns it
// into a ListResult when the value is built
public record JsonArrayResult(IReadOnlyList<Result> Items) : Result;

// Element is what the list holds, so an empty list still knows its default (engineSpec.md §2).
// a record compares Items by reference, not by content: two lists holding the same results are not ==
public record ListResult(FormulaType Element, IReadOnlyList<Result> Items) : Result;
