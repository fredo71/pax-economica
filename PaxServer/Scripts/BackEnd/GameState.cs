using System.Text.Json;
using System.Text.Json.Serialization;
using static GameStateChecks;

// the game document, read from wwwroot/europe.json and sent to the page as it is by GET /api/game/{token}.
// every constructor is what the deserializer calls: its parameter names are the property names, and each
// property's JSON key is its own name unless [JsonPropertyName] says otherwise
public class GameState
{
    public int Turn { get; private set; }
    [JsonPropertyName("Actor")]
    public Dictionary<string, Actor> Actors { get; }                        // keyed by actor tag
    public Dictionary<string, Province> Provinces { get; }                  // keyed by province id
    public World World { get; }

    [JsonConstructor]
    public GameState(int turn, Dictionary<string, Actor> actors, Dictionary<string, Province> provinces, World world)
    {
        Require(IsNotNegative(turn), $"turn cannot be negative, not {turn}");
        Turn = turn;
        Actors = actors;
        Provinces = provinces;
        World = world;
        CheckActorTags();
        CheckProvinceOwners();
        AssignPaths();
        CheckStoredProvinces();
    }

    // the first part of every path, as a formula writes it ("world.technology.tech")
    const string ActorsPathRoot = "actors";
    const string ProvincesPathRoot = "provinces";
    const string WorldPathRoot = "world";

    // a value is built before its holder, so only the game state, which sees the whole tree, can tell it where it sits
    void AssignPaths()
    {
        foreach ((string actorTag, Actor actor) in Actors)
        {
            AssignPaths($"{ActorsPathRoot}.{actorTag}", actor.Institutions);
            foreach ((string entityId, Entity entity) in actor.Entities)
            {
                entity.Location.Path = $"{ActorsPathRoot}.{actorTag}.{Actor.EntitiesStep}.{entityId}.{Entity.LocationName}";
            }
        }

        foreach ((string provinceId, Province province) in Provinces)
        {
            AssignPaths($"{ProvincesPathRoot}.{provinceId}", province.Institutions);
            province.Neighbors.Path = $"{ProvincesPathRoot}.{provinceId}.{Province.NeighborsName}";
        }

        AssignPaths(WorldPathRoot, World.Institutions);
    }

    static void AssignPaths(string holderPath, Dictionary<string, Institution> institutions)
    {
        foreach ((string institutionName, Institution institution) in institutions)
        {
            foreach ((string valueName, Value value) in institution.Values)
            {
                value.Path = $"{holderPath}.{institutionName}.{valueName}";
            }
        }
    }

    // "provinces.ad_06.institution_economy_province.gdp". null when any step is missing
    public Value? FindValue(string path)
    {
        string[] steps = path.Split('.');
        if (steps.Length < 2) return null;
        string root = steps[0];

        switch (root)
        {
            case WorldPathRoot:
                return World.FindValue(steps[1..]);
            case ActorsPathRoot:
                Actor? actor = Actors.GetValueOrDefault(steps[1]);
                return actor?.FindValue(steps[2..]);
            case ProvincesPathRoot:
                Province? province = Provinces.GetValueOrDefault(steps[1]);
                return province?.FindValue(steps[2..]);
            default:
                return null;
        }
    }

    // "provinces.be_wlx" gives "be_wlx". null when the path does not stop at a province that exists
    public string? FindProvinceId(string path)
    {
        string[] steps = path.Split('.');
        bool isProvincePath = steps.Length == 2 && steps[0] == ProvincesPathRoot;
        if (!isProvincePath) return null;
        string provinceId = steps[1];
        return Provinces.ContainsKey(provinceId) ? provinceId : null;
    }

    void CheckActorTags()
    {
        foreach (string actorTag in Actors.Keys)
        {
            Require(IsActorTag(actorTag), $"actor tag must be {ActorTagLength} lowercase letters, not \"{actorTag}\"");
        }
    }

    void CheckProvinceOwners()
    {
        foreach ((string provinceId, Province province) in Provinces)
        {
            bool ownerExists = Actors.ContainsKey(province.Owner);
            Require(ownerExists, $"province {provinceId} is owned by {province.Owner}, which is not an actor");
        }
    }

    // after AssignPaths, so the problem can name the value
    void CheckStoredProvinces()
    {
        foreach (Value value in GetValues())
        {
            CheckStoredProvince(value.CalculatedValue, value.Path);
        }
    }

    // a list is checked item by item, so a province inside a list (neighbors) is checked like one on its own
    void CheckStoredProvince(Result stored, string path)
    {
        if (stored is ListResult list)
        {
            foreach (Result item in list.Items)
            {
                CheckStoredProvince(item, path);
            }
            return;
        }

        if (stored is not ProvinceResult province) return;
        bool provinceExists = Provinces.ContainsKey(province.ProvinceId);
        Require(provinceExists, $"{path} holds {province.ProvinceId}, which is not a province");
    }

    // camelCase names, matched without regard to case: the same settings ASP.NET uses to send it to the page
    public static readonly JsonSerializerOptions WebNames = new(JsonSerializerDefaults.Web);

    // nothing is shared with the original; the copy goes through every constructor check again
    public GameState Copy()
    {
        string gameStateJson = JsonSerializer.Serialize(this, WebNames);
        return JsonSerializer.Deserialize<GameState>(gameStateJson, WebNames)!;
    }

    public void AdvanceTurn()
    {
        Turn++;
    }

    // every value of every actor (its institutions, then its entities), then of every province (its institutions,
    // then its neighbors), then of the world, each in order of its key so the order never varies
    public List<Value> GetValues()
    {
        List<Value> values = [];

        foreach (string actorTag in Actors.Keys.Order(StringComparer.Ordinal))
        {
            Actor actor = Actors[actorTag];
            AddValues(actor.Institutions, values);
            foreach (string entityId in actor.Entities.Keys.Order(StringComparer.Ordinal))
            {
                values.Add(actor.Entities[entityId].Location);
            }
        }

        foreach (string provinceId in Provinces.Keys.Order(StringComparer.Ordinal))
        {
            Province province = Provinces[provinceId];
            AddValues(province.Institutions, values);
            values.Add(province.Neighbors);
        }

        AddValues(World.Institutions, values);
        return values;
    }

    static void AddValues(Dictionary<string, Institution> institutions, List<Value> values)
    {
        foreach (string institutionName in institutions.Keys.Order(StringComparer.Ordinal))
        {
            Dictionary<string, Value> institutionValues = institutions[institutionName].Values;
            foreach (string valueName in institutionValues.Keys.Order(StringComparer.Ordinal))
            {
                values.Add(institutionValues[valueName]);
            }
        }
    }
}

public class Actor
{
    public string Name { get; }
    public string Colour { get; }
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Institutions { get; }           // keyed by institution name
    [JsonPropertyName("Entity")]
    public Dictionary<string, Entity> Entities { get; }                     // keyed by entity id, unique within this actor

    [JsonConstructor]
    public Actor(string name, string colour, Dictionary<string, Institution>? institutions = null, Dictionary<string, Entity>? entities = null)
    {
        Require(IsNonEmpty(name), "an actor has no name");
        Require(IsColour(colour), $"colour of actor {name} must look like #b426cf, not \"{colour}\"");
        Name = name;
        Colour = colour;
        Institutions = institutions ?? [];
        Entities = entities ?? [];
    }

    // the step of a path that leads into this actor's entities ("actors.bel.entities.army_1.location")
    public const string EntitiesStep = "entities";

    // steps start at an institution name ("institution_economy_province.gdp") or at "entities" ("entities.army_1.location").
    // null when any step is missing
    public Value? FindValue(string[] steps)
    {
        if (steps.Length == 0) return null;
        bool isEntityPath = steps[0] == EntitiesStep && steps.Length >= 2;
        if (isEntityPath)
        {
            Entity? entity = Entities.GetValueOrDefault(steps[1]);
            return entity?.FindValue(steps[2..]);
        }
        Institution? institution = Institutions.GetValueOrDefault(steps[0]);
        return institution?.FindValue(steps[1..]);
    }
}

public class Province
{
    public string Name { get; }
    public string Owner { get; }                                            // a key into Actors
    public Value Neighbors { get; }                                         // its result lists the provinces this one borders (§6)
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Institutions { get; }           // keyed by institution name

    // the name a formula uses for it, and the last step of its path
    public const string NeighborsName = "neighbors";
    const string NeighborsType = "list<ref(province)>";

    [JsonConstructor]
    public Province(string name, string owner, Value? neighbors, Dictionary<string, Institution>? institutions = null)
    {
        Require(IsNonEmpty(name), "a province has no name");
        Require(IsActorTag(owner), $"owner of province {name} must be {ActorTagLength} lowercase letters, not \"{owner}\"");
        Require(neighbors != null, $"province {name} has no neighbors");
        Require(neighbors.Type == NeighborsType, $"neighbors of province {name} must be of type {NeighborsType}, not \"{neighbors.Type}\"");
        Name = name;
        Owner = owner;
        Neighbors = neighbors;
        Institutions = institutions ?? [];
    }

    // steps are "neighbors", or start at an institution name ("institution_economy_province.gdp"). null when any step is missing
    public Value? FindValue(string[] steps)
    {
        if (steps.Length == 0) return null;
        bool isNeighbors = steps.Length == 1 && steps[0] == NeighborsName;
        if (isNeighbors) return Neighbors;
        Institution? institution = Institutions.GetValueOrDefault(steps[0]);
        return institution?.FindValue(steps[1..]);
    }
}

// owned by the actor it is filed under, so it carries no owner of its own
public class Entity
{
    public string Name { get; }                                             // "Belgian Army"
    public string Type { get; }                                             // "entity_army", not checked: templates do not exist yet
    public Value Location { get; }                                          // its result is a key into Provinces (§10.2)

    // the name a formula uses for it, and the last step of its path
    public const string LocationName = "location";
    const string LocationType = "ref(province)";

    [JsonConstructor]
    public Entity(string name, string type, Value? location)
    {
        Require(IsNonEmpty(name), "an entity has no name");
        Require(IsNonEmpty(type), $"entity {name} has no type");
        Require(location != null, $"entity {name} has no location");
        Require(location.Type == LocationType, $"location of entity {name} must be of type {LocationType}, not \"{location.Type}\"");
        Name = name;
        Type = type;
        Location = location;
    }

    // the one remaining step is "location". null when it is anything else
    public Value? FindValue(string[] steps)
    {
        bool isLocation = steps.Length == 1 && steps[0] == LocationName;
        return isLocation ? Location : null;
    }
}

public class World
{
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Institutions { get; }           // keyed by institution name

    [JsonConstructor]
    public World(Dictionary<string, Institution>? institutions = null)
    {
        Institutions = institutions ?? [];
    }

    // steps start at an institution name ("technology.tech"). null when any step is missing
    public Value? FindValue(string[] steps)
    {
        if (steps.Length == 0) return null;
        Institution? institution = Institutions.GetValueOrDefault(steps[0]);
        return institution?.FindValue(steps[1..]);
    }
}

public class Institution
{
    public string DisplayName { get; }                                      // "Economy"
    public Dictionary<string, Value> Values { get; }                        // keyed by value name ("gdp")

    [JsonConstructor]
    public Institution(string displayName, Dictionary<string, Value> values)
    {
        Require(IsNonEmpty(displayName), "an institution has no display name");
        DisplayName = displayName;
        Values = values;
    }

    // the one remaining step is a value name ("gdp"). null when it is missing or more steps follow
    public Value? FindValue(string[] steps)
    {
        bool isOneStep = steps.Length == 1;
        return isOneStep ? Values.GetValueOrDefault(steps[0]) : null;
    }
}

public class Value
{
    public string DisplayName { get; }                                      // "GDP"
    public string Type { get; }                                             // "float"
    public string Formula { get; }                                          // evaluated every tick: "0.5", "prev.base + growth*prev.base"
    [JsonPropertyName("calculated_value")]
    [JsonConverter(typeof(ResultJsonConverter))]
    public Result CalculatedValue                                           // of its Type once built: StoredResults converts what was read
    {
        get;
        internal set
        {
            bool isInfinite = value is NumberResult number && !IsFiniteFigure(number.Figure);
            Require(!isInfinite, $"calculated value of {DisplayName} must be a finite number");
            field = value;
        }
    }
    public string Unit { get; }                                             // " M$"
    public string Description { get; }
    [JsonIgnore]
    public string Path { get; internal set; } = "";                         // "provinces.ad_06.institution_economy_province.gdp", set by GameState

    [JsonConstructor]
    public Value(string displayName, string type, string formula, Result calculatedValue, string unit = "", string description = "")
    {
        Require(IsNonEmpty(displayName), "a value has no display name");
        Require(IsNonEmpty(type), $"value {displayName} has no type");
        Require(IsNonEmpty(formula), $"value {displayName} has no formula");
        DisplayName = displayName;
        Type = type;
        Formula = formula;
        CalculatedValue = StoredResults.ConvertToDeclaredType(calculatedValue, type, displayName);
        Unit = unit;
        Description = description;
    }
}
