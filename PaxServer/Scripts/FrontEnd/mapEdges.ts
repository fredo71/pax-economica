// moves the map while the mouse rests at an edge of it

const edgeWidth = 50;                    // in pixels
const speedInPixelsPerSecond = 700;
const millisecondsBeforeMoving = 100;    // so that crossing the edge to reach the browser's tabs does not move the map
const longestFrameInSeconds = 0.1;       // after a pause (a hidden tab), the map must not jump by all the time missed
const millisecondsPerSecond = 1000;

let map: L.Map;                          // set by startEdgeMovement, which runs once
let mousePosition: L.Point | null = null;   // null while the mouse cannot move the map: over a panel, dragging, or gone
let edgeReachedTime: number | null = null;
let lastFrameTime = 0;

export function startEdgeMovement(createdMap: L.Map): void {
  map = createdMap;
  document.addEventListener("pointermove", followMouse);
  document.documentElement.addEventListener("pointerleave", forgetMouse);
  requestAnimationFrame(moveMapAtEdge);
}

function followMouse(event: PointerEvent): void {
  const isMouse = event.pointerType === "mouse";   // a finger is never gone: after a tap at an edge, the map would never stop
  const isButtonHeld = event.buttons !== 0;
  const isOverMap: boolean = map.getContainer().contains(event.target as Node);
  const canMoveMap = isMouse && !isButtonHeld && isOverMap;
  mousePosition = canMoveMap ? map.mouseEventToContainerPoint(event) : null;
}

function forgetMouse(): void {
  mousePosition = null;
}

// the browser calls this before every frame it draws, and not at all while the tab is hidden
function moveMapAtEdge(frameTime: number): void {
  requestAnimationFrame(moveMapAtEdge);
  const secondsPassed: number = Math.min((frameTime - lastFrameTime) / millisecondsPerSecond, longestFrameInSeconds);
  lastFrameTime = frameTime;

  const direction: L.Point = findDirection();
  const isAtEdge = direction.x !== 0 || direction.y !== 0;
  if (!isAtEdge || !document.hasFocus()) {
    edgeReachedTime = null;
    return;
  }
  edgeReachedTime ??= frameTime;
  const isTooSoon = frameTime - edgeReachedTime < millisecondsBeforeMoving;
  if (isTooSoon) return;
  map.panBy(direction.multiplyBy(speedInPixelsPerSecond * secondsPassed), { animate: false });
}

// -1, 0 or 1 on each axis, so a corner moves the map both ways
function findDirection(): L.Point {
  if (mousePosition === null) return L.point(0, 0);
  const size: L.Point = map.getSize();
  return L.point(findAxisDirection(mousePosition.x, size.x), findAxisDirection(mousePosition.y, size.y));
}

function findAxisDirection(position: number, length: number): number {
  if (position < edgeWidth) return -1;
  if (position >= length - edgeWidth) return 1;
  return 0;
}
