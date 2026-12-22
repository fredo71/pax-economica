using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using static GameStateChecks;

// the game document, read from wwwroot/europe.json. the page never sees it, only the GameView built from it.
// every constructor is what the deserializer calls: its parameter names are the property names, and each
// property's JSON key is its own name unless [JsonPropertyName] says otherwise
public class GameState
{
    public int Turn { get; private set; }
    public int Seed { get; }                                                // every draw of chance is a function of it (engineSpec.md §2 Chance)
    // the schema every institution follows (engineSpec.md §7.3): one per institution, used on any holder.
    // never ticked: a template only says what an instance may carry, and what it reads as when absent
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Templates { get; }              // keyed by institution name
    // what a new entity is copied from: a whole entity standing nowhere, one per type. never ticked, and no entity of
    // the game
    [JsonPropertyName("Entity")]
    public Dictionary<string, Entity> EntityTemplates { get; }              // keyed by entity type ("entity_army")
    // the scenario's functions (engineSpec.md §2, Functions), each its Python source as a list of lines, keyed by name.
    // read and checked by FunctionReader and FunctionChecker when a game is created, and read again for every call
    public Dictionary<string, List<string>> Functions { get; }
    // what the player can do, keyed by id ("move"). ActionChecker checks them when a game is created
    public Dictionary<string, ScenarioAction> Actions { get; }
    public string Player { get; }                                           // the tag of the nation being played
    [JsonPropertyName("Actor")]
    public Dictionary<string, Actor> Actors { get; }                        // keyed by actor tag
    public Dictionary<string, Province> Provinces { get; }                  // keyed by province id
    public World World { get; }
    // the ids of every entity that is gone ("bel.army_1"). a formula may still name one by its path: it then reads
    // the empty entity, where an id that never existed is refused as a typo
    public List<string> DestroyedEntities { get; }

    [JsonConstructor]
    public GameState(int turn, Dictionary<string, Institution>? templates, Dictionary<string, Actor> actors, Dictionary<string, Province> provinces, World world, int seed = 0, Dictionary<string, List<string>>? functions = null, List<string>? destroyedEntities = null, Dictionary<string, Entity>? entityTemplates = null, Dictionary<string, ScenarioAction>? actions = null, string? player = null)
    {
        Require(IsNotNegative(turn), $"turn cannot be negative, not {turn}");
        Turn = turn;
        Seed = seed;
        Templates = templates ?? [];
        Functions = functions ?? [];
        Actions = actions ?? [];
        Actors = actors;
        Provinces = provinces;
        World = world;
        DestroyedEntities = destroyedEntities ?? [];
        EntityTemplates = entityTemplates ?? [];
        CheckActorTags();
        Require(player != null, "the document does not say which nation is the Player");
        Require(Actors.ContainsKey(player), $"the Player is {player}, which is not an actor");
        Player = player;
        Require(!Provinces.ContainsKey(NowhereId), $"no province may be called {NowhereId}: that id stands for no province at all");
        CheckEntitiesFollowTemplates();
        CheckCreationRules();
        AssignPaths();
        CheckInstitutionsFollowTemplates();
        CheckStoredRefs();
    }

    // the default province (engineSpec.md §3): an id naming no province, where something that is nowhere stands.
    // it carries nothing, and the map has no outline for it
    public const string NowhereId = "nowhere";

    // the default actor: a tag naming no actor, and the owner of nowhere. it cannot be a real actor's tag,
    // which is always three letters
    public const string NobodyTag = "nobody";

    // the default entity: an id naming no entity. owned by nobody, standing nowhere, carrying nothing. a real entity's
    // id always holds a dot (bel.army_1), so it cannot be one
    public const string NothingId = "nothing";

    public const string EntitiesPathRoot = "entities";

    // the first part of every path, as a formula writes it ("world.technology.tech")
    public const string ActorsPathRoot = "actors";
    public const string ProvincesPathRoot = "provinces";
    public const string WorldPathRoot = "world";
    // only for naming a template's values in messages: FindValue has no such root, so a formula cannot read a template
    const string TemplatesPathRoot = "templates";

    // a value is built before its holder, so only the game state, which sees the whole tree, can tell it where it sits
    void AssignPaths()
    {
        foreach ((string actorTag, Actor actor) in Actors)
        {
            AssignPaths($"{ActorsPathRoot}.{actorTag}", actor.Institutions);
            foreach ((string entityId, Entity entity) in actor.Entities)
            {
                AssignEntityPaths(actorTag, entityId, entity);
            }
            foreach ((string ruleName, CreationRule rule) in actor.Creates)
            {
                string rulePath = $"{ActorsPathRoot}.{actorTag}.{Actor.CreatesStep}.{ruleName}";
                rule.CountValue.Path = $"{rulePath}.{CreationRule.CountName}";
                rule.LocationValue.Path = $"{rulePath}.{CreationRule.LocationName}";
            }
        }

        foreach ((string provinceId, Province province) in Provinces)
        {
            province.Owner.Path = $"{ProvincesPathRoot}.{provinceId}.{Province.OwnerName}";
            AssignPaths($"{ProvincesPathRoot}.{provinceId}", province.Institutions);
        }

        AssignPaths(WorldPathRoot, World.Institutions);
        AssignPaths(TemplatesPathRoot, Templates);
    }

    static void AssignEntityPaths(string actorTag, string entityId, Entity entity)
    {
        string entityPath = $"{ActorsPathRoot}.{actorTag}.{Actor.EntitiesStep}.{entityId}";
        entity.Location.Path = $"{entityPath}.{Entity.LocationName}";
        if (entity.DestructionCheck != null) entity.DestructionCheck.Path = $"{entityPath}.{Entity.DestroyedWhenName}";
        AssignPaths(entityPath, entity.Institutions);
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

    // "provinces.ad_06.institution_economy_province.gdp". a holder that does not carry a value its template declares
    // gives the template's value, so it reads as the template's figure (engineSpec.md §3, §7.3).
    // null when the holder does not exist, or no template declares the value
    public Value? FindValue(string path)
    {
        string[] steps = path.Split('.');
        if (steps.Length < 2) return null;
        string root = steps[0];

        switch (root)
        {
            case WorldPathRoot:
                Value? carriedByWorld = World.FindValue(steps[1..]);
                return carriedByWorld ?? FindTemplateValue(steps[1..]);
            case ActorsPathRoot:
                bool isEntityPath = steps.Length >= 5 && steps[2] == Actor.EntitiesStep;
                if (isEntityPath) return FindEntityValue($"{steps[1]}.{steps[3]}", steps[4..]);
                Actor? actor = Actors.GetValueOrDefault(steps[1]);
                if (actor == null) return null;
                Value? carriedByActor = actor.FindValue(steps[2..]);
                return carriedByActor ?? FindTemplateValue(steps[2..]);
            case ProvincesPathRoot:
                return FindProvinceValue(steps[1], steps[2..]);
            default:
                return null;
        }
    }

    // "actors.bel" gives "bel". null when the path does not stop at an actor that exists
    public string? FindActorTag(string path)
    {
        string[] steps = path.Split('.');
        bool isActorPath = steps.Length == 2 && steps[0] == ActorsPathRoot;
        if (!isActorPath) return null;
        string actorTag = steps[1];
        return Actors.ContainsKey(actorTag) ? actorTag : null;
    }

    // the engine's own field on a province (engineSpec.md §6). nowhere is owned by nobody
    public Result FindProvinceOwner(string provinceId)
    {
        bool isNowhere = provinceId == NowhereId;
        if (isNowhere) return new ActorResult(NobodyTag);
        return Provinces[provinceId].Owner.CalculatedValue;
    }

    // what the holder at that path carries: the world, an actor, a province or an entity. null when there is none
    public Dictionary<string, Institution>? FindInstitutions(string holderPath)
    {
        if (holderPath == WorldPathRoot) return World.Institutions;
        string? actorTag = FindActorTag(holderPath);
        if (actorTag != null) return Actors[actorTag].Institutions;
        string? provinceId = FindProvinceId(holderPath);
        if (provinceId != null) return Provinces.GetValueOrDefault(provinceId)?.Institutions;
        string? entityId = FindEntityId(holderPath);
        if (entityId != null) return FindEntity(entityId)?.Institutions;
        return null;
    }

    // every province, actor and entity it names exists. nowhere, nobody and nothing are none
    public bool HasEveryReference(Result result)
    {
        if (result is ProvinceResult province) return Provinces.ContainsKey(province.ProvinceId);
        if (result is ActorResult actor) return Actors.ContainsKey(actor.ActorTag);
        if (result is EntityResult entity) return FindEntity(entity.EntityId) != null;
        if (result is ListResult list) return list.Items.All(HasEveryReference);
        return true;
    }

    // steps are an institution, or an institution and a value. only what the holder itself carries counts, never its
    // template; nowhere, nobody and nothing carry nothing
    public bool IsCarriedBy(Result holder, string[] steps)
    {
        Dictionary<string, Institution>? institutions = null;
        if (holder is ProvinceResult province) institutions = Provinces.GetValueOrDefault(province.ProvinceId)?.Institutions;
        if (holder is ActorResult actor) institutions = Actors.GetValueOrDefault(actor.ActorTag)?.Institutions;
        if (holder is EntityResult entity) institutions = FindEntity(entity.EntityId)?.Institutions;
        if (institutions == null) return false;

        Institution? institution = institutions.GetValueOrDefault(steps[0]);
        if (institution == null) return false;
        bool isInstitutionOnly = steps.Length == 1;
        return isInstitutionOnly || institution.Values.ContainsKey(steps[1]);
    }

    // steps are "location", or an institution and a value. what the entity carries, or else its template's value;
    // the empty entity and a destroyed one carry nothing. null when the entity never existed, or no template declares
    // the value
    public Value? FindEntityValue(string entityId, string[] steps)
    {
        Entity? entity = FindEntity(entityId);
        bool isNothing = entityId == NothingId || DestroyedEntities.Contains(entityId);
        if (entity == null && !isNothing) return null;
        Value? carriedByEntity = entity?.FindValue(steps);
        return carriedByEntity ?? FindTemplateValue(steps);
    }

    // "bel.army_1": the owner's tag, then the entity's id within it. null when there is no such entity
    public Entity? FindEntity(string entityId)
    {
        string[] parts = entityId.Split('.');
        bool isTagAndId = parts.Length == 2;
        if (!isTagAndId) return null;
        Actor? owner = Actors.GetValueOrDefault(parts[0]);
        return owner?.Entities.GetValueOrDefault(parts[1]);
    }

    // "actors.bel.entities.army_1" gives "bel.army_1", or nothing once that army is destroyed. null when the path does
    // not stop at an entity, or at one that never existed
    public string? FindEntityId(string path)
    {
        string[] steps = path.Split('.');
        bool isEntityPath = steps.Length == 4 && steps[0] == ActorsPathRoot && steps[2] == Actor.EntitiesStep;
        if (!isEntityPath) return null;
        string entityId = $"{steps[1]}.{steps[3]}";
        bool isDestroyed = DestroyedEntities.Contains(entityId);
        if (isDestroyed) return NothingId;
        return FindEntity(entityId) == null ? null : entityId;
    }

    // the engine's own fields on an entity (engineSpec.md §10.2): the actor it is filed under, and where it stands.
    // the empty entity is owned by nobody and stands nowhere
    public string FindEntityOwner(string entityId)
    {
        bool isNothing = entityId == NothingId;
        if (isNothing) return NobodyTag;
        return entityId.Split('.')[0];
    }

    public Result FindEntityLocation(string entityId)
    {
        Entity? entity = FindEntity(entityId);
        if (entity == null) return new ProvinceResult(NowhereId);
        return entity.Location.CalculatedValue;
    }

    // what an actor carries, or else its template's value. nobody carries nothing, so it always reads the
    // template's. null when the actor does not exist, or no template declares the value
    public Value? FindActorValue(string actorTag, string institutionName, string valueName)
    {
        string[] steps = [institutionName, valueName];
        bool isNobody = actorTag == NobodyTag;
        if (isNobody) return FindTemplateValue(steps);
        Actor? actor = Actors.GetValueOrDefault(actorTag);
        if (actor == null) return null;
        Value? carriedByActor = actor.FindValue(steps);
        return carriedByActor ?? FindTemplateValue(steps);
    }

    // steps are "owner", or an institution and a value. what the province carries, or else its template's value;
    // nowhere carries nothing. null when the province does not exist, or no template declares the value
    public Value? FindProvinceValue(string provinceId, string[] steps)
    {
        bool isNowhere = provinceId == NowhereId;
        if (isNowhere) return FindTemplateValue(steps);
        Province? province = Provinces.GetValueOrDefault(provinceId);
        if (province == null) return null;
        Value? carriedByProvince = province.FindValue(steps);
        return carriedByProvince ?? FindTemplateValue(steps);
    }

    // steps are an institution and a value ("institution_geography.neighbors"). null when no template declares them
    public Value? FindTemplateValue(string[] steps)
    {
        bool isInstitutionAndValue = steps.Length == 2;
        if (!isInstitutionAndValue) return null;
        Institution? template = Templates.GetValueOrDefault(steps[0]);
        return template?.Values.GetValueOrDefault(steps[1]);
    }

    // "provinces.be_wlx" gives "be_wlx", and "provinces.nowhere" gives nowhere. null when the path does not stop
    // at a province that exists
    public string? FindProvinceId(string path)
    {
        string[] steps = path.Split('.');
        bool isProvincePath = steps.Length == 2 && steps[0] == ProvincesPathRoot;
        if (!isProvincePath) return null;
        string provinceId = steps[1];
        bool isKnown = provinceId == NowhereId || Provinces.ContainsKey(provinceId);
        return isKnown ? provinceId : null;
    }

    void CheckActorTags()
    {
        foreach (string actorTag in Actors.Keys)
        {
            Require(IsActorTag(actorTag), $"actor tag must be {ActorTagLength} lowercase letters, not \"{actorTag}\"");
        }
    }

    // every entity has a template of its type and carries no institution that template lacks, though it need not carry
    // them all. a template is filed under the type it gives its copies
    void CheckEntitiesFollowTemplates()
    {
        foreach ((string entityType, Entity template) in EntityTemplates)
        {
            Require(template.Type == entityType, $"the entity template {entityType} says its type is {template.Type}");
        }

        foreach ((string actorTag, Actor actor) in Actors)
        {
            foreach ((string entityId, Entity entity) in actor.Entities)
            {
                Entity? template = EntityTemplates.GetValueOrDefault(entity.Type);
                Require(template != null, $"{actorTag}.{entityId} is of type {entity.Type}, which has no template in the document's top-level Entity block");
                foreach (string institutionName in entity.Institutions.Keys)
                {
                    bool isInTemplate = template.Institutions.ContainsKey(institutionName);
                    Require(isInTemplate, $"{actorTag}.{entityId} carries {institutionName}, which its template {entity.Type} does not");
                }
            }
        }
    }

    // a rule's name becomes a step of its entities' paths (actors.bel.entities.army_2), so a formula must be able to read it
    void CheckCreationRules()
    {
        foreach ((string actorTag, Actor actor) in Actors)
        {
            foreach ((string ruleName, CreationRule rule) in actor.Creates)
            {
                Require(IsPathStep(ruleName), $"the Creates rule \"{ruleName}\" of {actorTag} must be named with letters, digits and underscores only, starting with a letter");
                bool hasTemplate = EntityTemplates.ContainsKey(rule.Template);
                Require(hasTemplate, $"{ActorsPathRoot}.{actorTag}.{Actor.CreatesStep}.{ruleName} copies {rule.Template}, which has no template in the document's top-level Entity block");
            }
        }
    }

    // engineSpec.md §7.3: every institution has a template, and every value it carries is declared there with the
    // same Type, changeable in both or in neither. only the template lists actions, and an instance need not carry every
    // value. after AssignPaths, so a problem can name the value
    void CheckInstitutionsFollowTemplates()
    {
        foreach ((string actorTag, Actor actor) in Actors)
        {
            CheckInstitutionsFollowTemplates($"{ActorsPathRoot}.{actorTag}", actor.Institutions);
            foreach ((string entityId, Entity entity) in actor.Entities)
            {
                CheckInstitutionsFollowTemplates($"{ActorsPathRoot}.{actorTag}.{Actor.EntitiesStep}.{entityId}", entity.Institutions);
            }
        }

        foreach ((string provinceId, Province province) in Provinces)
        {
            CheckInstitutionsFollowTemplates($"{ProvincesPathRoot}.{provinceId}", province.Institutions);
        }

        CheckInstitutionsFollowTemplates(WorldPathRoot, World.Institutions);
    }

    void CheckInstitutionsFollowTemplates(string holderPath, Dictionary<string, Institution> institutions)
    {
        foreach ((string institutionName, Institution institution) in institutions)
        {
            Institution? template = Templates.GetValueOrDefault(institutionName);
            Require(template != null, $"{holderPath}.{institutionName} has no template in the document's top-level Institution block");
            Require(institution.ActionIds.Count == 0, $"{holderPath}.{institutionName} lists actions, which only its template does");
            foreach ((string valueName, Value value) in institution.Values)
            {
                Value? declared = template.Values.GetValueOrDefault(valueName);
                Require(declared != null, $"{value.Path} is not declared by the template {institutionName}");
                Require(value.Type == declared.Type, $"{value.Path} is of type \"{value.Type}\", but the template {institutionName} declares \"{declared.Type}\"");
                Require(value.IsChangeable == declared.IsChangeable, $"{value.Path} is of kind \"{value.Kind}\", but the template {institutionName} declares \"{declared.Kind}\"");
            }
        }
    }

    // after AssignPaths, so the problem can name the value. a template's figures are checked too, since a holder
    // that does not carry a value reads them
    void CheckStoredRefs()
    {
        foreach (Value value in GetValues())
        {
            CheckStoredRef(value.CalculatedValue, value.Path);
        }

        foreach (Institution template in Templates.Values)
        {
            foreach (Value declared in template.Values.Values)
            {
                CheckStoredRef(declared.CalculatedValue, declared.Path);
            }
        }
    }

    // a stored province or actor must exist. a list is checked item by item, so a ref inside a list is checked like
    // one on its own
    void CheckStoredRef(Result stored, string path)
    {
        if (stored is ListResult list)
        {
            foreach (Result item in list.Items)
            {
                CheckStoredRef(item, path);
            }
            return;
        }

        if (stored is ProvinceResult province)
        {
            bool provinceExists = province.ProvinceId == NowhereId || Provinces.ContainsKey(province.ProvinceId);
            Require(provinceExists, $"{path} holds {province.ProvinceId}, which is not a province");
        }
        if (stored is ActorResult actor)
        {
            bool actorExists = actor.ActorTag == NobodyTag || Actors.ContainsKey(actor.ActorTag);
            Require(actorExists, $"{path} holds {actor.ActorTag}, which is not an actor");
        }
        if (stored is EntityResult entity)
        {
            bool entityExists = entity.EntityId == NothingId || FindEntity(entity.EntityId) != null;
            Require(entityExists, $"{path} holds {entity.EntityId}, which is not an entity");
        }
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

    // a copy of the template, numbered after every entity that owner ever had under that name
    public void AddEntity(string ownerTag, string ruleName, string entityType, Result location)
    {
        int number = FindNextEntityNumber(ownerTag, ruleName);
        string entityId = $"{ruleName}_{number}";
        string templateJson = JsonSerializer.Serialize(EntityTemplates[entityType], WebNames);
        Entity copy = JsonSerializer.Deserialize<Entity>(templateJson, WebNames)!;
        Entity entity = new($"{copy.Name} {number}", copy.Type, copy.Location, copy.Institutions, copy.DestroyedWhen);
        entity.Location.CalculatedValue = location;
        AssignEntityPaths(ownerTag, entityId, entity);
        Actors[ownerTag].Entities[entityId] = entity;
    }

    // counts the destroyed ones too: a number used twice would make what remembers the old entity find the new one
    int FindNextEntityNumber(string ownerTag, string ruleName)
    {
        int highest = 0;
        string prefix = $"{ownerTag}.{ruleName}_";
        List<string> usedIds = [.. ListEntityIds(), .. DestroyedEntities];
        foreach (string usedId in usedIds)
        {
            if (!usedId.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string suffix = usedId[prefix.Length..];
            bool isNumbered = int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int number);
            if (isNumbered) highest = Math.Max(highest, number);
        }
        return highest + 1;
    }

    // every stored ref to it becomes nothing, and every list loses it, since a stored entity must exist (CheckStoredRef)
    public void RemoveEntity(string entityId)
    {
        string[] parts = entityId.Split('.');
        Actors[parts[0]].Entities.Remove(parts[1]);
        DestroyedEntities.Add(entityId);
        foreach (Value value in GetValues())
        {
            value.CalculatedValue = ForgetEntity(value.CalculatedValue, entityId);
        }
    }

    static Result ForgetEntity(Result stored, string entityId)
    {
        bool isTheEntity = stored is EntityResult entity && entity.EntityId == entityId;
        if (isTheEntity) return new EntityResult(NothingId);
        if (stored is not ListResult list) return stored;

        List<Result> kept = [];
        foreach (Result item in list.Items)
        {
            bool isForgotten = item is EntityResult listed && listed.EntityId == entityId;
            if (!isForgotten) kept.Add(ForgetEntity(item, entityId));
        }
        return new ListResult(list.Element, kept);
    }

    // sorted, so the root `provinces` walks in the same order on every run (engineSpec.md §2: every set comes out sorted by id)
    public List<string> ListProvinceIds()
    {
        return Provinces.Keys.Order(StringComparer.Ordinal).ToList();
    }

    // sorted, for the same reason as ListProvinceIds
    public List<string> ListActorTags()
    {
        return Actors.Keys.Order(StringComparer.Ordinal).ToList();
    }

    // every entity's id ("bel.army_1"), sorted for the same reason as ListProvinceIds
    public List<string> ListEntityIds()
    {
        List<string> entityIds = [];
        foreach ((string actorTag, Actor actor) in Actors)
        {
            foreach (string idWithinOwner in actor.Entities.Keys)
            {
                entityIds.Add($"{actorTag}.{idWithinOwner}");
            }
        }
        return entityIds.Order(StringComparer.Ordinal).ToList();
    }

    // every value of every actor (its institutions, its entities, then its creation rules), then of every province, then of the world,
    // each in order of its key so the order never varies
    public List<Value> GetValues()
    {
        List<Value> values = [];

        foreach (string actorTag in Actors.Keys.Order(StringComparer.Ordinal))
        {
            Actor actor = Actors[actorTag];
            AddValues(actor.Institutions, values);
            foreach (string entityId in actor.Entities.Keys.Order(StringComparer.Ordinal))
            {
                Entity entity = actor.Entities[entityId];
                values.Add(entity.Location);
                if (entity.DestructionCheck != null) values.Add(entity.DestructionCheck);
                AddValues(entity.Institutions, values);
            }
            foreach (string ruleName in actor.Creates.Keys.Order(StringComparer.Ordinal))
            {
                values.Add(actor.Creates[ruleName].CountValue);
                values.Add(actor.Creates[ruleName].LocationValue);
            }
        }

        foreach (string provinceId in Provinces.Keys.Order(StringComparer.Ordinal))
        {
            Province province = Provinces[provinceId];
            values.Add(province.Owner);
            AddValues(province.Institutions, values);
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
    // the entities it creates on its own. keyed by the name they are numbered under: "army" gives army_1, army_2
    public Dictionary<string, CreationRule> Creates { get; }

    [JsonConstructor]
    public Actor(string name, string colour, Dictionary<string, Institution>? institutions = null, Dictionary<string, Entity>? entities = null, Dictionary<string, CreationRule>? creates = null)
    {
        Require(IsNonEmpty(name), "an actor has no name");
        Require(IsColour(colour), $"colour of actor {name} must look like #b426cf, not \"{colour}\"");
        Name = name;
        Colour = colour;
        Institutions = institutions ?? [];
        Entities = entities ?? [];
        Creates = creates ?? [];
    }

    // the step of a path that leads into this actor's entities ("actors.bel.entities.army_1.location")
    public const string EntitiesStep = "entities";

    // the same for its creation rules ("actors.bel.creates.army.count"), only for naming them in messages: FindValue does
    // not know it, so no formula can read a rule
    public const string CreatesStep = "creates";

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

// what a nation creates each turn: Count copies of an entity template, standing at Location. both are formulas
public class CreationRule
{
    public string Count { get; }                                            // an int formula: 0 creates nothing
    public string Template { get; }                                         // a key into EntityTemplates
    public string Location { get; }                                         // a ref(province) formula
    // the two formulas as values, so they are type-checked and evaluated like every other one
    [JsonIgnore]
    public Value CountValue { get; }
    [JsonIgnore]
    public Value LocationValue { get; }

    // the last step of each value's path
    public const string CountName = "count";
    public const string LocationName = "location";
    const string CountType = "int";
    const string LocationType = "ref(province)";

    [JsonConstructor]
    public CreationRule(string? count, string? template, string? location)
    {
        Require(count != null, "a Creates rule has no count");
        Require(template != null, "a Creates rule has no template");
        Require(location != null, "a Creates rule has no location");
        Count = count;
        Template = template;
        Location = location;
        CountValue = new Value(CountName, CountType, count, new NumberResult(0));
        LocationValue = new Value(LocationName, LocationType, location, new ProvinceResult(GameState.NowhereId));
    }
}

public class Province
{
    public string Name { get; }
    public Value Owner { get; }                                             // its result is a key into Actors, or nobody
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Institutions { get; }           // keyed by institution name

    // the name a formula uses for it, and the last step of its path
    public const string OwnerName = "owner";
    const string OwnerType = "ref(actor)";

    [JsonConstructor]
    public Province(string name, Value? owner, Dictionary<string, Institution>? institutions = null)
    {
        Require(IsNonEmpty(name), "a province has no name");
        Require(owner != null, $"province {name} has no owner");
        Require(owner.Type == OwnerType, $"owner of province {name} must be of type {OwnerType}, not \"{owner.Type}\"");
        Name = name;
        Owner = owner;
        Institutions = institutions ?? [];
    }

    // steps are "owner", or an institution and a value ("institution_economy_province.gdp"). null when any step is missing
    public Value? FindValue(string[] steps)
    {
        bool isOwner = steps.Length == 1 && steps[0] == OwnerName;
        if (isOwner) return Owner;
        if (steps.Length == 0) return null;
        Institution? institution = Institutions.GetValueOrDefault(steps[0]);
        return institution?.FindValue(steps[1..]);
    }
}

// owned by the actor it is filed under, so it carries no owner of its own
public class Entity
{
    public string Name { get; }                                             // "Belgian Army"
    public string Type { get; }                                             // "entity_army", a key into EntityTemplates
    public Value Location { get; }                                          // its result is a key into Provinces (§10.2)
    [JsonPropertyName("Destroyed_when")]
    public string? DestroyedWhen { get; }                                   // a bool formula (§10.6). null: nothing can destroy it
    // DestroyedWhen as a value, so it is type-checked and evaluated like every other formula
    [JsonIgnore]
    public Value? DestructionCheck { get; }
    [JsonPropertyName("Institution")]
    public Dictionary<string, Institution> Institutions { get; }           // keyed by institution name, like any holder's

    // the name a formula uses for it, and the last step of its path
    public const string LocationName = "location";
    const string LocationType = "ref(province)";

    // the last step of DestructionCheck's path, only for naming it in messages: FindValue does not know it, so no
    // formula can read it
    public const string DestroyedWhenName = "destroyed_when";
    const string DestroyedWhenType = "bool";

    [JsonConstructor]
    public Entity(string name, string type, Value? location, Dictionary<string, Institution>? institutions = null, string? destroyedWhen = null)
    {
        Require(IsNonEmpty(name), "an entity has no name");
        Require(IsNonEmpty(type), $"entity {name} has no type");
        Require(location != null, $"entity {name} has no location");
        Require(location.Type == LocationType, $"location of entity {name} must be of type {LocationType}, not \"{location.Type}\"");
        Name = name;
        Type = type;
        Location = location;
        Institutions = institutions ?? [];
        DestroyedWhen = destroyedWhen;
        if (destroyedWhen != null) DestructionCheck = new Value(DestroyedWhenName, DestroyedWhenType, destroyedWhen, new BooleanResult(false));
    }

    // steps are "location", or an institution and a value ("institution_army.strength"). null when any step is missing
    public Value? FindValue(string[] steps)
    {
        bool isLocation = steps.Length == 1 && steps[0] == LocationName;
        if (isLocation) return Location;
        if (steps.Length == 0) return null;
        Institution? institution = Institutions.GetValueOrDefault(steps[0]);
        return institution?.FindValue(steps[1..]);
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
    [JsonPropertyName("Actions")]
    public List<string> ActionIds { get; }                                  // the actions done on it, keys into GameState.Actions. only a template lists them

    [JsonConstructor]
    public Institution(string displayName, Dictionary<string, Value> values, List<string>? actionIds = null)
    {
        Require(IsNonEmpty(displayName), "an institution has no display name");
        DisplayName = displayName;
        Values = values;
        ActionIds = actionIds ?? [];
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
    public string Kind { get; }                                             // "formula" when the document does not say, "value" or "changeable"
    public string? Formula { get; }                                         // evaluated every tick: "0.5", "prev.base + growth*prev.base". null when changeable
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
    [JsonIgnore]
    public bool IsChangeable => Kind == ChangeableKind;                     // it keeps its figure until an action changes it

    public const string FormulaKind = "formula";
    public const string ValueKind = "value";                                // calculated every tick, exactly as a formula is
    public const string ChangeableKind = "changeable";

    [JsonConstructor]
    public Value(string displayName, string type, string? formula, Result calculatedValue, string unit = "", string description = "", string kind = FormulaKind)
    {
        Require(IsNonEmpty(displayName), "a value has no display name");
        Require(IsNonEmpty(type), $"value {displayName} has no type");
        Require(kind is FormulaKind or ValueKind or ChangeableKind, $"value {displayName} is of kind \"{kind}\", which is not {FormulaKind}, {ValueKind} or {ChangeableKind}");
        bool isCalculated = kind != ChangeableKind;
        if (isCalculated) Require(!string.IsNullOrWhiteSpace(formula), $"value {displayName} has no formula");
        else Require(formula == null, $"value {displayName} is {ChangeableKind}, so it cannot have a formula");
        DisplayName = displayName;
        Type = type;
        Kind = kind;
        Formula = formula;
        CalculatedValue = StoredResults.ConvertToDeclaredType(calculatedValue, type, displayName);
        Unit = unit;
        Description = description;
    }
}
