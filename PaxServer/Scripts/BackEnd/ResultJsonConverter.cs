using System.Text.Json;
using System.Text.Json.Serialization;

// a calculated_value is written as a plain number or a plain string, so the document stays readable for the AI
// and the page. a bool is stored as 1 or 0, so a BooleanResult never reaches here
public class ResultJsonConverter : JsonConverter<Result>
{
    // throws JsonException on any other kind of token, which refuses the document (as GameStateChecks.Require does)
    public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return new NumberResult(reader.GetDouble());
        if (reader.TokenType == JsonTokenType.String) return new TextResult(reader.GetString()!);
        throw new JsonException($"a calculated_value must be a number or a string, not {reader.TokenType}");
    }

    public override void Write(Utf8JsonWriter writer, Result result, JsonSerializerOptions options)
    {
        if (result is NumberResult number) writer.WriteNumberValue(number.Figure);
        else if (result is TextResult text) writer.WriteStringValue(text.Text);
        else throw new InvalidOperationException($"{result} cannot be stored: only numbers and text are");
    }
}
