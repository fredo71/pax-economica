using System.Text.Json.Serialization;
using static GameStateChecks;

// something the player can do, read from the document's top-level Actions block. an institution's template lists the ids
// of the actions done on it. every field must be written, and ActionChecker checks what they say
public class ScenarioAction
{
    public string DisplayName { get; }                                      // "Move"
    public string Description { get; }
    public string Condition { get; }                                        // a bool formula, which may read the player but no parameter
    public List<ActionParameter> Parameters { get; }                        // what the player chooses
    public List<ActionEffect> Effects { get; }                              // all applied together, or none

    [JsonConstructor]
    public ScenarioAction(string displayName, string description, string condition, List<ActionParameter>? parameters, List<ActionEffect>? effects)
    {
        Require(IsNonEmpty(displayName), "an action has no display name");
        Require(IsNonEmpty(description), $"action {displayName} has no description");
        Require(IsNonEmpty(condition), $"action {displayName} has no condition");
        Require(parameters != null, $"action {displayName} has no list of parameters");
        Require(effects != null && effects.Count > 0, $"action {displayName} has no effects");
        DisplayName = displayName;
        Description = description;
        Condition = condition;
        Parameters = parameters;
        Effects = effects;
    }
}

public class ActionParameter
{
    public string Name { get; }                                             // what the action's formulas call it: "goal"
    public string Type { get; }                                             // "ref(province)", as a value's Type
    public string Condition { get; }                                        // a bool formula, which may read the player and this parameter only

    [JsonConstructor]
    public ActionParameter(string name, string type, string condition)
    {
        Require(IsNonEmpty(name), "a parameter of an action has no name");
        Require(IsNonEmpty(type), $"parameter {name} has no type");
        Require(IsNonEmpty(condition), $"parameter {name} has no condition");
        Name = name;
        Type = type;
        Condition = condition;
    }
}

public class ActionEffect
{
    public string EffectType { get; }
    [JsonPropertyName("Value")]
    public string ValueName { get; }                                        // a changeable value of the institution: "destination"
    public string To { get; }                                               // a formula giving its new figure

    // the only type of effect that exists yet
    public const string ChangeValueType = "change_value";

    [JsonConstructor]
    public ActionEffect(string effectType, string valueName, string to)
    {
        Require(IsNonEmpty(effectType), "an effect of an action has no effect type");
        Require(IsNonEmpty(valueName), $"a {effectType} effect names no value");
        Require(IsNonEmpty(to), $"the effect on {valueName} does not say what to change it to");
        EffectType = effectType;
        ValueName = valueName;
        To = to;
    }
}

// what the page sends when the player clicks OK. Target is the path of the institution acted on
// ("actors.fra.entities.army_1.institution_army"), and Arguments holds what was chosen for each parameter
public class ActionOrder
{
    [JsonPropertyName("Action")]
    public string ActionId { get; }                                         // "move", a key into the game's Actions
    public string Target { get; }
    public Dictionary<string, Result> Arguments { get; }                    // keyed by parameter name

    [JsonConstructor]
    public ActionOrder(string actionId, string target, Dictionary<string, Result>? arguments)
    {
        Require(IsNonEmpty(actionId), "an order names no action");
        Require(IsNonEmpty(target), $"the order {actionId} has no target");
        Require(arguments != null, $"the order {actionId} has no arguments");
        ActionId = actionId;
        Target = target;
        Arguments = arguments;
    }
}
