import * as debugPanel from "./debugPanel.js";
import { clearProblems, describeError, reportProblem } from "./errorBox.js";
import { Game } from "./game.js";
import { fetchCurrentGame, runTick } from "./gameApi.js";
import { createMap, updateMap } from "./map.js";
import { findElement } from "./pageElements.js";
import * as sidePanel from "./sidePanel.js";

const tickButtonElementId = "tick-button";   // the <button> in index.html, switched off until the first game is shown

let gameRequestCount = 0;

start();

// any failure ends here, and the page says why
async function start(): Promise<void> {
  try {
    await createMap();
    await showCurrentGame();
    findElement(tickButtonElementId).addEventListener("click", runTurn);
    setTickButtonEnabled(true);
  } catch (error) {
    reportError(error);
  }
}

// the button is off meanwhile: the answers to two quick clicks could arrive in the wrong order
async function runTurn(): Promise<void> {
  setTickButtonEnabled(false);
  clearProblems();
  try {
    await runTick();
    await showCurrentGame();
  } catch (error) {
    reportError(error);
  }
  setTickButtonEnabled(true);
}

// also called once an action is done
export async function showCurrentGame(): Promise<void> {
  gameRequestCount++;
  const requestNumber: number = gameRequestCount;
  const game: Game = await fetchCurrentGame();
  // an action and a turn can each ask for the game at the same time: an older answer must not replace a newer one
  const isOutdated = requestNumber !== gameRequestCount;
  if (isOutdated) return;
  updateMap(game);
  sidePanel.showGame(game);
  debugPanel.showGame(game);
}

function setTickButtonEnabled(isEnabled: boolean): void {
  findElement(tickButtonElementId).toggleAttribute("disabled", !isEnabled);
}

function reportError(error: unknown): void {
  reportProblem(describeError(error));
}
