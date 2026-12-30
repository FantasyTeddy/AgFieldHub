const key = "lastFarm";

/** The farm that was open last: in this browser tab, or, for a new tab, in this browser. */
export function lastFarm(): string | null {
  return sessionStorage.getItem(key) ?? localStorage.getItem(key);
}

/** Whether this browser tab had the farm open. */
export function wasOpenHere(id: string | undefined): boolean {
  return id !== undefined && sessionStorage.getItem(key) === id;
}

export function rememberFarm(id: string) {
  sessionStorage.setItem(key, id);
  localStorage.setItem(key, id);
}
