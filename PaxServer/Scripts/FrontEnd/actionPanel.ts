import { Action, ActionOrder, Parameter } from "./action.js";
import { describeError, reportProblem } from "./errorBox.js";
import { fetchActions, runAction } from "./gameApi.js";
import { showCurrentGame } from "./main.js";
import { cloneTemplate, findElement, findIn } from "./pageElements.js";

const actionListTitle = "Actions";
const doneMessage = "Done";
const textType = "str";
const referencePrefix = "ref(";

// what the player typed for one action and has not sent yet
interface Draft {
  readonly target: string;
  readonly actionId: string;
  readonly texts: Map<string, string>;   // by parameter name: "goal" → "fr_18"
}

// how the last order went
interface Outcome {
  readonly target: string;
  readonly actionId: string;
  readonly message: string;
}

// what the player can do on one province or entity. the province panel and the entity panel each have their own
export class ActionPanel {
  private readonly containerId: string;                      // a <div> in index.html
  private holderPath: string | null = null;
  private actions: readonly Action[] = [];
  private requestCount = 0;
  private isListOpen = false;
  private readonly openActionIds: Set<string> = new Set();   // by id, so an action stays open from one army to the next
  private readonly drafts: Draft[] = [];                     // of every holder, each kept until its order is done
  private outcome: Outcome | null = null;

  constructor(containerId: string) {
    this.containerId = containerId;
  }

  // called again each turn: what a holder can do changes with the game
  async showHolder(holderPath: string): Promise<void> {
    const isSameHolder = holderPath === this.holderPath;
    if (!isSameHolder) this.actions = [];
    this.holderPath = holderPath;
    this.outcome = null;
    this.draw();

    this.requestCount++;
    const requestNumber: number = this.requestCount;
    try {
      const actions: readonly Action[] = await fetchActions(holderPath);
      // the player may have clicked something else before the server answered
      const isOutdated = requestNumber !== this.requestCount;
      if (isOutdated) return;
      this.actions = actions;
      this.draw();
    } catch (error) {
      reportProblem(describeError(error));
    }
  }

  private setListOpen(isOpen: boolean): void {
    if (isOpen === this.isListOpen) return;
    this.isListOpen = isOpen;
    this.draw();
  }

  private setActionOpen(actionId: string, isOpen: boolean): void {
    const wasOpen: boolean = this.openActionIds.has(actionId);
    if (wasOpen === isOpen) return;
    if (isOpen) this.openActionIds.add(actionId);
    else this.openActionIds.delete(actionId);
    this.draw();
  }

  // the one change that does not redraw: a rebuilt box would lose the cursor at every key
  private saveText(action: Action, parameterName: string, text: string): void {
    let draft: Draft | undefined = this.findDraft(action);
    if (draft === undefined) {
      draft = { target: action.target, actionId: action.id, texts: new Map() };
      this.drafts.push(draft);
    }
    draft.texts.set(parameterName, text);
  }

  private async sendOrder(action: Action): Promise<void> {
    const order: ActionOrder = this.buildOrder(action);
    let message: string;
    try {
      const refusal: string | null = await runAction(order);
      const isDone = refusal === null;
      if (isDone) {
        this.removeDraft(action);
        await showCurrentGame();
      }
      message = refusal ?? doneMessage;
    } catch (error) {
      message = describeError(error);
    }
    this.outcome = { target: action.target, actionId: action.id, message };
    this.draw();
  }

  private buildOrder(action: Action): ActionOrder {
    const draft: Draft | undefined = this.findDraft(action);
    const chosen: Record<string, unknown> = {};
    for (const parameter of action.parameters) {
      const text: string = draft?.texts.get(parameter.name) ?? "";
      chosen[parameter.name] = convertText(text, parameter.type);
    }
    return { Action: action.id, Target: action.target, Arguments: chosen };
  }

  private findDraft(action: Action): Draft | undefined {
    return this.drafts.find(draft => isAbout(draft, action));
  }

  private removeDraft(action: Action): void {
    const index: number = this.drafts.findIndex(draft => isAbout(draft, action));
    const hasDraft = index >= 0;
    if (hasDraft) this.drafts.splice(index, 1);
  }

  // a holder with no actions shows no list at all, not an empty one
  private draw(): void {
    const container: HTMLElement = findElement(this.containerId);
    container.replaceChildren();
    const hasActions = this.actions.length > 0;
    if (!hasActions) return;

    const list: DocumentFragment = buildDropdown(actionListTitle, this.isListOpen, isOpen => this.setListOpen(isOpen));
    const listContent: HTMLElement = findIn(list, ".dropdown-content");
    for (const action of this.actions) {
      listContent.append(this.buildAction(action));
    }
    container.append(list);
  }

  private buildAction(action: Action): DocumentFragment {
    const isActionOpen: boolean = this.openActionIds.has(action.id);
    const dropdown: DocumentFragment = buildDropdown(action.displayName, isActionOpen, isOpen => this.setActionOpen(action.id, isOpen));

    const content: DocumentFragment = cloneTemplate("action-template");
    findIn(content, ".action-description").textContent = action.description;
    const parameterList: HTMLElement = findIn(content, ".action-parameters");
    for (const parameter of action.parameters) {
      parameterList.append(this.buildParameter(action, parameter));
    }
    findIn(content, ".action-done").addEventListener("click", () => this.sendOrder(action));
    const isOutcomeHere: boolean = this.outcome !== null && isAbout(this.outcome, action);
    findIn(content, ".action-outcome").textContent = isOutcomeHere ? this.outcome!.message : "";

    findIn(dropdown, ".dropdown-content").append(content);
    return dropdown;
  }

  private buildParameter(action: Action, parameter: Parameter): DocumentFragment {
    const row: DocumentFragment = cloneTemplate("parameter-template");
    findIn(row, ".value-name").textContent = parameter.name;
    findIn(row, ".parameter-choices").textContent = parameter.choices?.join(", ") ?? "";

    const textBox: HTMLElement = findIn(row, ".parameter-text");
    if (!(textBox instanceof HTMLInputElement)) throw new Error("the parameter template's .parameter-text is not an <input>");
    textBox.value = this.findDraft(action)?.texts.get(parameter.name) ?? "";
    textBox.addEventListener("input", () => this.saveText(action, parameter.name, textBox.value));
    return row;
  }
}

function isAbout(draftOrOutcome: Draft | Outcome, action: Action): boolean {
  return draftOrOutcome.target === action.target && draftOrOutcome.actionId === action.id;
}

function buildDropdown(title: string, isOpen: boolean, onToggle: (isOpen: boolean) => void): DocumentFragment {
  const dropdown: DocumentFragment = cloneTemplate("dropdown-template");
  findIn(dropdown, ".dropdown-title").textContent = title;
  const details: HTMLElement = findIn(dropdown, ".dropdown");
  if (!(details instanceof HTMLDetailsElement)) throw new Error("the dropdown template's .dropdown is not a <details>");
  details.open = isOpen;
  details.addEventListener("toggle", () => onToggle(details.open));
  return dropdown;
}

// numbers, true, false and lists are typed as JSON writes them: 3, true, ["fr_18", "fr_49"].
// what cannot be read is sent as text, and the server says what is wrong with it
function convertText(text: string, type: string): unknown {
  const isText: boolean = type === textType || type.startsWith(referencePrefix);
  if (isText) return text;
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}
