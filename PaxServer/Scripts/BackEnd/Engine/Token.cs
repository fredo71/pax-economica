// Position is where the token starts in the formula, counted from 0, so an error can point at it
public record Token(TokenKind Kind, string Text, int Position);
