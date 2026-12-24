// the red box that tells the player something went wrong
import { findElement } from "./pageElements.js";

const errorTextElementId = "error-text";   // the <pre> in index.html

// adds a line to the red box and lets the page carry on
export function reportProblem(problem: string): void {
  findElement(errorTextElementId).append(`${problem}\n`);
  console.error(problem);
}

export function describeError(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}

export function clearProblems(): void {
  findElement(errorTextElementId).textContent = "";
}
