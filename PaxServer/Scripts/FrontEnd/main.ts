import * as debugPanel from "./debugPanel.js";
import { Game } from "./game.js";
import { createGame, fetchGame, runTick } from "./gameApi.js";
import { createMap, updateMap } from "./map.js";
import { clearProblems, findElement, reportProblem } from "./page.js";
import * as sidePanel from "./sidePanel.js";

const tickButtonElementId = "tick-button";   // the <button> in index.html, switched off until the first game is shown
const tokenStorageKey = "gameToken";   // sessionStorage: one per tab, kept through a refresh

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
    const token: string | null = sessionStorage.getItem(tokenStorageKey);
    if (token === null) throw new Error("there is no game to run a turn on: reload the page");
    const tickRan: boolean = await runTick(token);
    if (!tickRan) throw new Error("this game has expired: reload the page to start a new one");
    await showCurrentGame();
  } catch (error) {
    reportError(error);
  }
  setTickButtonEnabled(true);
}

async function showCurrentGame(): Promise<void> {
  const game: Game = await fetchCurrentGame();
  updateMap(game);
  sidePanel.showGame(game);
  debugPanel.showGame(game);
}

// the tab's game, or a new one when the tab has none yet or its game has expired
async function fetchCurrentGame(): Promise<Game> {
  const storedToken: string | null = sessionStorage.getItem(tokenStorageKey);
  if (storedToken !== null) {
    const storedGame: Game | null = await fetchGame(storedToken);
    if (storedGame !== null) return storedGame;
  }
  const newToken: string = await createGame();
  sessionStorage.setItem(tokenStorageKey, newToken);
  const newGame: Game | null = await fetchGame(newToken);
  if (newGame === null) throw new Error("the server lost the game it just created");
  return newGame;
}

function setTickButtonEnabled(isEnabled: boolean): void {
  findElement(tickButtonElementId).toggleAttribute("disabled", !isEnabled);
}

function reportError(error: unknown): void {
  const message: string = error instanceof Error ? error.message : String(error);
  reportProblem(message);
}
