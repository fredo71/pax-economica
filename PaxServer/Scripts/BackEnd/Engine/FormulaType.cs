// what kind of result a formula, or one part of it, gives, worked out without evaluating it.
// records compare by content, so two lists of the same element type are equal
public abstract record FormulaType;

// a whole number (engineSpec.md §2): written without a decimal point, it may go wherever a float is expected, never the reverse
public record IntegerType : FormulaType;

public record FloatType : FormulaType;

public record BooleanType : FormulaType;

// ref(province): its result is a ProvinceResult
public record ProvinceType : FormulaType;

// list[...]: what it holds is part of the type, so an empty list still knows what it would hold
public record ListType(FormulaType Element) : FormulaType;

// ref(actor): its result is an ActorResult
public record ActorType : FormulaType;

// ref(entity): its result is an EntityResult
public record EntityType : FormulaType;

// str: text, as Python spells it. its result is a TextResult
public record TextType : FormulaType;
