using System.Text.Json;
using System.Text.Json.Serialization;

// a calculated_value is written as a plain number, true/false or a string, so the document stays readable for the
// AI and the page. the token alone cannot say what a string means: StoredResults does that, from the value's Type
public class ResultJsonConverter : JsonConverter<Result>
{
    // throws JsonException on any other kind of token, which refuses the document (as GameStateChecks.Require does)
    public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return new NumberResult(reader.GetDouble());
        if (reader.TokenType == JsonTokenType.True) return new BooleanResult(true);
        if (reader.TokenType == JsonTokenType.False) return new BooleanResult(false);
        if (reader.TokenType == JsonTokenType.String) return new TextResult(reader.GetString()!);
        throw new JsonException($"a calculated_value must be a number, true, false or a string, not {reader.TokenType}");
    }

    public override void Write(Utf8JsonWriter writer, Result result, JsonSerializerOptions options)
    {
        if (result is NumberResult number) writer.WriteNumberValue(number.Figure);
        else if (result is BooleanResult boolean) writer.WriteBooleanValue(boolean.IsTrue);
        else if (result is TextResult text) writer.WriteStringValue(text.Text);
        else if (result is ProvinceResult province) writer.WriteStringValue(province.ProvinceId);
        else throw new InvalidOperationException($"{result} has no way to be written yet");
    }
}
