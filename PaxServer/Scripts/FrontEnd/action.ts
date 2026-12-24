// what the player can do, field for field as ActionLister.cs sends it, and the order sent back, as ScenarioAction.cs
// reads it. nothing checks either here: a field renamed there must be renamed here

export interface Action {
  readonly id: string;               // "move"
  readonly target: string;           // "actors.fra.entities.army_1.institution_army": sent back as it is with the order
  readonly displayName: string;      // "Move"
  readonly description: string;
  readonly parameters: readonly Parameter[];
}

export interface Parameter {
  readonly name: string;             // "goal"
  readonly type: string;             // "ref(province)", "float", "list[str]"
  readonly choices: readonly string[] | null;   // the ids that may be chosen, or null when the type is not one reference
}

export interface ActionOrder {
  readonly Action: string;
  readonly Target: string;
  readonly Arguments: Readonly<Record<string, unknown>>;   // keyed by parameter name
}
