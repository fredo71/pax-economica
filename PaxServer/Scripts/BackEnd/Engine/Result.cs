using System.Text.Json.Serialization;

// what evaluating a formula, or one part of it, gives
[JsonConverter(typeof(ResultJsonConverter))]
public abstract record Result;

public record NumberResult(double Figure) : Result;

public record BooleanResult(bool IsTrue) : Result;

// text: a str value's result, and a string as the document wrote it, which a value declared ref(...) turns into a
// ProvinceResult, an ActorResult or an EntityResult when it is built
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
