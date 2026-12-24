import { ActionPanel } from "./actionPanel.js";
import { Entity, Game, Owner, Province } from "./game.js";
import { findElement } from "./pageElements.js";
import * as sidePanel from "./sidePanel.js";

const panelElementId = "entity-panel";   // the <aside> in index.html
const nowhereLabel = "Nowhere";          // shown as the location of an entity that stands on no province

const actionPanel = new ActionPanel("entity-actions");

let shownGame: Game | null = null;
// an id, not an Entity: each turn brings a new game, and the id finds the selected entity's new figures in it
let selectedEntityId: string | null = null;

export function showGame(game: Game): void {
  const isSameGame = game === shownGame;
  if (isSameGame) return;
  shownGame = game;
  const isDestroyed: boolean = selectedEntityId !== null && !game.entities.some(entity => entity.id === selectedEntityId);
  if (isDestroyed) {
    selectedEntityId = null;
    sidePanel.hideEntity();
  }
  drawPanel();
  showActions();
}

export function selectEntity(entityId: string): void {
  const isSameEntity = entityId === selectedEntityId;
  if (isSameEntity) return;
  selectedEntityId = entityId;
  drawPanel();
  showActions();
}

function showActions(): void {
  const entity: Entity | null = findSelectedEntity();
  if (entity !== null) actionPanel.showHolder(entity.path);
}

function drawPanel(): void {
  const entity: Entity | null = findSelectedEntity();
  if (entity === null) return;

  fillName(entity.name);
  fillOwner(entity.owner);
  fillLocation(findProvince(entity.location));
}

function findSelectedEntity(): Entity | null {
  if (selectedEntityId === null) return null;
  return shownGame?.entities.find(entity => entity.id === selectedEntityId) ?? null;
}

function findProvince(provinceId: string | null): Province | null {
  return shownGame?.provinces.find(province => province.id === provinceId) ?? null;
}

function fillName(entityName: string): void {
  findElement("entity-name").textContent = entityName;
}

// the panel's top border is the strip that ties the window to the owner, as on the province panel
function fillOwner(owner: Owner): void {
  findElement(panelElementId).style.borderTopColor = owner.colour;
  findElement("entity-owner-swatch").style.backgroundColor = owner.colour;
  findElement("entity-owner-name").textContent = owner.name;
}

// standing nowhere, there is no province to go to, so the button shows the word and is switched off
function fillLocation(location: Province | null): void {
  const locationLink: HTMLElement = findElement("entity-location");
  const isNowhere = location === null;
  locationLink.textContent = isNowhere ? nowhereLabel : location.name;
  locationLink.toggleAttribute("disabled", isNowhere);
  // onclick, not addEventListener: this button is never rebuilt, so each redraw would stack one more listener
  locationLink.onclick = isNowhere ? null : () => sidePanel.selectProvince(location.id);
}
