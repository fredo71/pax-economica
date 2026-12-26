import * as debugPanel from "./debugPanel.js";
import { EntityDot, entityClassName } from "./entityDot.js";
import { reportProblem } from "./errorBox.js";
import { Entity, Game, Province } from "./game.js";
import { startEdgeMovement } from "./mapEdges.js";
import { findElement } from "./pageElements.js";
import { Outline, ProvinceShape, provinceClassName } from "./provinceShape.js";
import * as sidePanel from "./sidePanel.js";

const mapFileUrl = "provinces.geojson";
const mapElementId = "map";                     // the <div> in index.html
const europeCentre: L.LatLngTuple = [50, 10];
const startingZoom = 4;
const millisecondsPerSecond = 1000;

// no +/- buttons: the panel covers the top-left corner they sit in. the wheel, double-click and pinch still zoom
const mapOptions: L.MapOptions = { zoomControl: false };

let map: L.Map;                                 // set by createMap, which runs once, before any update
const provinceShapes = new Map<string, ProvinceShape>();   // by province id
const entityDots = new Map<string, EntityDot>();           // by entity id
let lastFrameTime = 0;

// ---- once, when the page loads ----

export async function createMap(): Promise<void> {
  map = L.map(findElement(mapElementId), mapOptions);
  map.setView(europeCentre, startingZoom);
  map.on("click", hidePanelsOnSeaClick);

  const outlines: readonly Outline[] = await downloadOutlines();
  for (const outline of outlines) {
    provinceShapes.set(outline.properties.id, new ProvinceShape(map, outline));
  }
  requestAnimationFrame(moveDots);
  startEdgeMovement(map);
}

// the map hears every click, province and entity clicks included; those have their own listeners
function hidePanelsOnSeaClick(event: L.LeafletMouseEvent): void {
  const clickedElement = event.originalEvent.target as Element;
  const clickedProvince: boolean = clickedElement.classList.contains(provinceClassName);
  const clickedEntity: boolean = clickedElement.classList.contains(entityClassName);
  if (clickedProvince || clickedEntity) return;
  sidePanel.hide();
  debugPanel.selectProvince(null);
}

async function downloadOutlines(): Promise<readonly Outline[]> {
  const response: Response = await fetch(mapFileUrl);
  if (!response.ok) throw new Error(`${mapFileUrl}: ${response.status}`);
  const mapFile: { features: Outline[] } = await response.json();
  return mapFile.features;
}

// ---- every turn ----

export function updateMap(game: Game): void {
  updateProvinces(game.provinces);
  updateEntities(game.entities);
}

// the map and the game must hold the same provinces, so a difference either way is a mistake
function updateProvinces(provinces: readonly Province[]): void {
  const unmatchedOutlineIds = new Set<string>(provinceShapes.keys());
  for (const province of provinces) {
    unmatchedOutlineIds.delete(province.id);
    const shape: ProvinceShape | undefined = provinceShapes.get(province.id);
    if (shape === undefined) reportProblem(`province ${province.id} has no outline on the map`);
    else shape.recolour(province);
  }
  for (const id of unmatchedOutlineIds) {
    reportProblem(`outline ${id} has no province in the game`);
  }
}

// entities come and go, so a difference is normal: once the new ones are added and the gone ones removed,
// the map and the game hold the same entities
function updateEntities(entities: readonly Entity[]): void {
  const dotTargets: ReadonlyMap<string, L.LatLng> = findDotTargets(entities);
  addMissingDots(entities, dotTargets);
  removeLeftoverDots(dotTargets);
  for (const [entityId, target] of dotTargets) {
    entityDots.get(entityId)?.setTarget(target);
  }
}

// where each entity's dot should end up, by entity id. leaves out an entity that stands nowhere,
// or in a province with no outline, which updateProvinces reports
function findDotTargets(entities: readonly Entity[]): ReadonlyMap<string, L.LatLng> {
  const dotTargets = new Map<string, L.LatLng>();
  for (const entity of entities) {
    if (entity.location === null) continue;
    const shape: ProvinceShape | undefined = provinceShapes.get(entity.location);
    if (shape !== undefined) dotTargets.set(entity.id, shape.centre);
  }
  return dotTargets;
}

function addMissingDots(entities: readonly Entity[], dotTargets: ReadonlyMap<string, L.LatLng>): void {
  for (const entity of entities) {
    const target: L.LatLng | undefined = dotTargets.get(entity.id);
    const hasDot: boolean = entityDots.has(entity.id);
    if (target === undefined || hasDot) continue;
    entityDots.set(entity.id, new EntityDot(map, entity, target));
  }
}

function removeLeftoverDots(dotTargets: ReadonlyMap<string, L.LatLng>): void {
  for (const [entityId, dot] of entityDots) {
    if (dotTargets.has(entityId)) continue;
    dot.remove();
    entityDots.delete(entityId);
  }
}

// ---- every frame ----

// the browser calls this before every frame it draws, and not at all while the tab is hidden
function moveDots(frameTime: number): void {
  const secondsPassed: number = (frameTime - lastFrameTime) / millisecondsPerSecond;
  lastFrameTime = frameTime;
  for (const dot of entityDots.values()) {
    dot.moveTowardTarget(secondsPassed);
  }
  requestAnimationFrame(moveDots);
}
