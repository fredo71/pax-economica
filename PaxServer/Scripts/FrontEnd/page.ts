// helpers for the page itself, shared by every module that touches index.html

const errorTextElementId = "error-text";   // the <pre> in index.html

// throws if index.html lacks the element, which is a mistake in the page itself
export function findElement(elementId: string): HTMLElement {
  const element: HTMLElement | null = document.getElementById(elementId);
  if (!element) throw new Error(`index.html has no element with id "${elementId}"`);
  return element;
}

export function cloneTemplate(templateId: string): DocumentFragment {
  const template: HTMLElement = findElement(templateId);
  if (!(template instanceof HTMLTemplateElement)) throw new Error(`#${templateId} is not a <template>`);
  return template.content.cloneNode(true) as DocumentFragment;
}

// looks inside a fragment that isn't attached to the page yet, so findElement's getElementById can't reach it
export function findIn(fragment: DocumentFragment, selector: string): HTMLElement {
  const element: Element | null = fragment.querySelector(selector);
  if (!(element instanceof HTMLElement)) throw new Error(`template is missing an element matching "${selector}"`);
  return element;
}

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
