using System.Text.Json;
using System.Text.Json.Serialization;

// a calculated_value is written as a plain number, true/false, a string or a list of those, so the document stays
// readable for the AI and the page. the token alone cannot say what a string means: StoredResults does that, from the value's Type
public class ResultJsonConverter : JsonConverter<Result>
{
    // throws JsonException on any other kind of token, which refuses the document (as GameStateChecks.Require does)
    public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return new NumberResult(reader.GetDouble());
        if (reader.TokenType == JsonTokenType.True) return new BooleanResult(true);
        if (reader.TokenType == JsonTokenType.False) return new BooleanResult(false);
        if (reader.TokenType == JsonTokenType.String) return new TextResult(reader.GetString()!);
        if (reader.TokenType == JsonTokenType.StartArray) return ReadList(ref reader, options);
        throw new JsonException($"a calculated_value must be a number, true, false, a string or a list, not {reader.TokenType}");
    }

    // each item is read by Read itself. stops on the closing ], which is where a converter must leave the reader
    JsonArrayResult ReadList(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        List<Result> items = [];
        reader.Read();
        while (reader.TokenType != JsonTokenType.EndArray)
        {
            Result item = Read(ref reader, typeof(Result), options);
            items.Add(item);
            reader.Read();
        }
        return new JsonArrayResult(items);
    }

    public override void Write(Utf8JsonWriter writer, Result result, JsonSerializerOptions options)
    {
        if (result is NumberResult number) writer.WriteNumberValue(number.Figure);
        else if (result is BooleanResult boolean) writer.WriteBooleanValue(boolean.IsTrue);
        else if (result is TextResult text) writer.WriteStringValue(text.Text);
        else if (result is ProvinceResult province) writer.WriteStringValue(province.ProvinceId);
        else if (result is ActorResult actor) writer.WriteStringValue(actor.ActorTag);
        else if (result is EntityResult entity) writer.WriteStringValue(entity.EntityId);
        else if (result is ListResult list) WriteList(writer, list.Items, options);
        else if (result is JsonArrayResult array) WriteList(writer, array.Items, options);
        else throw new InvalidOperationException($"{result} has no way to be written yet");
    }

    // the element type is not written: the value's declared Type already says it
    void WriteList(Utf8JsonWriter writer, IReadOnlyList<Result> items, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (Result item in items)
        {
            Write(writer, item, options);
        }
        writer.WriteEndArray();
    }
}
