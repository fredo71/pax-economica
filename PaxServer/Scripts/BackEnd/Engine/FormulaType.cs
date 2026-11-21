// what kind of result a formula, or one part of it, gives, worked out without evaluating it.
// records compare by content, so once lists exist, two lists of the same element type will be equal
public abstract record FormulaType;

public record NumberType : FormulaType;

public record BooleanType : FormulaType;

// ref(province): its result is a ProvinceResult
public record ProvinceType : FormulaType;

// list[...]: what it holds is part of the type, so an empty list still knows what it would hold
public record ListType(FormulaType Element) : FormulaType;

// ref(actor): its result is an ActorResult
public record ActorType : FormulaType;
