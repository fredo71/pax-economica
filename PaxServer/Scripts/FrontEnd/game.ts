// what the server sends after every turn, field for field as GameView.cs builds it. nothing checks it here:
// renaming a field there without renaming it here compiles, and the page then shows "undefined"

export interface Game {
  readonly provinces: readonly Province[];
  readonly entities: readonly Entity[];
}

export interface Province {
  readonly id: string;               // "fr_18", the same id as in provinces.geojson
  readonly path: string;             // "provinces.fr_18", to ask the server for its actions
  readonly name: string;             // "Cher"
  readonly owner: Owner;
  readonly institutions: readonly Institution[];
}

export interface Entity {
  readonly id: string;               // "bel.army_1"
  readonly path: string;             // "actors.bel.entities.army_1", to ask the server for its actions
  readonly name: string;             // "Belgian Army"
  readonly owner: Owner;
  readonly location: string | null;  // a province's id, or null when it stands nowhere
}

export interface Owner {
  readonly name: string;             // "France"
  readonly colour: string;           // "#b426cf"
}

export interface Institution {
  readonly name: string;             // "institution_economy_province"
  readonly displayName: string;      // "Economy"
  readonly values: readonly Value[];
}

export interface Value {
  readonly displayName: string;      // "GDP"
  readonly figure: Figure | readonly Figure[];
  readonly unit: string;             // " M$": put right after the figure, so it carries its own leading space if it wants one
  readonly description: string;
}

export type Figure = number | boolean | string;
