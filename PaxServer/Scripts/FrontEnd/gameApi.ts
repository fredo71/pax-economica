// the calls the page makes to the server's game endpoint. it keeps the token of the tab's game, so no other file needs it
import { Action, ActionOrder } from "./action.js";
import { Game } from "./game.js";

const gamesUrl = "api/game";
const tokenStorageKey = "gameToken";   // sessionStorage: one per tab, kept through a refresh
const badRequestStatus = 400;
const notFoundStatus = 404;

// the tab's game, or a new one when the tab has none yet or its game has expired
export async function fetchCurrentGame(): Promise<Game> {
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

async function createGame(): Promise<string> {
  const response: Response = await fetch(gamesUrl, { method: "POST" });
  if (!response.ok) throw new Error(`${gamesUrl}: ${response.status}`);
  const token: string = await response.json();
  return token;
}

// null if the game has expired
async function fetchGame(token: string): Promise<Game | null> {
  const gameUrl = `${gamesUrl}/${token}`;
  const response: Response = await fetch(gameUrl);
  const gameHasExpired = response.status === notFoundStatus;
  if (gameHasExpired) return null;
  if (!response.ok) throw new Error(`${gameUrl}: ${response.status}`);
  const game: Game = await response.json();
  return game;
}

export async function runTick(): Promise<void> {
  const tickUrl = `${findGameUrl()}/tick`;
  const response: Response = await fetch(tickUrl, { method: "POST" });
  requireAnswer(response, tickUrl);
}

export async function fetchActions(holderPath: string): Promise<readonly Action[]> {
  const actionsUrl = `${findGameUrl()}/actions?holder=${encodeURIComponent(holderPath)}`;
  const response: Response = await fetch(actionsUrl);
  requireAnswer(response, actionsUrl);
  const actions: readonly Action[] = await response.json();
  return actions;
}

// why the server refused the order, or null when it is done
export async function runAction(order: ActionOrder): Promise<string | null> {
  const actionUrl = `${findGameUrl()}/action`;
  const response: Response = await fetch(actionUrl, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(order),
  });
  const isRefused = response.status === badRequestStatus;
  if (isRefused) {
    const refusal: { message: string } = await response.json();
    return refusal.message;
  }
  requireAnswer(response, actionUrl);
  return null;
}

function findGameUrl(): string {
  const token: string | null = sessionStorage.getItem(tokenStorageKey);
  if (token === null) throw new Error("this tab has no game: reload the page");
  return `${gamesUrl}/${token}`;
}

function requireAnswer(response: Response, url: string): void {
  const gameHasExpired = response.status === notFoundStatus;
  if (gameHasExpired) throw new Error("this game has expired: reload the page to start a new one");
  if (!response.ok) throw new Error(`${url}: ${response.status}`);
}
