// what kind of result a formula, or one part of it, gives, worked out without evaluating it.
// records compare by content, so once lists exist, two lists of the same element type will be equal
public abstract record FormulaType;

public record NumberType : FormulaType;

public record BooleanType : FormulaType;

// ref(province): held as a TextResult with the province id
public record ProvinceType : FormulaType;
