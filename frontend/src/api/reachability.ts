import { useSyncExternalStore } from "react";
import { ApiProblem, NoAnswer } from "./client.ts";

/** Whether the server answered last time, and when it last did. */
export interface Reachability {
  reachable: boolean;
  /** When the server last answered, in milliseconds; null before its first answer. */
  lastAnswerAt: number | null;
}

let current: Reachability = { reachable: true, lastAnswerAt: null };
const listeners = new Set<() => void>();

function set(next: Reachability) {
  const changed = next.reachable !== current.reachable;
  current = next;
  if (changed) {
    listeners.forEach((listener) => listener());
  }
}

/** The server gave no answer, or a reverse proxy in front of it said so. */
export function isUnreachable(error: unknown): boolean {
  return (
    error instanceof NoAnswer ||
    (error instanceof ApiProblem &&
      error.code === "Unexpected" &&
      [502, 503, 504].includes(error.status))
  );
}

/**
 * Whether the server answered with an error. Without an answer, a page that was loaded before stays as it is, below the
 * note that says so.
 */
export function isRefused(error: unknown): boolean {
  return error !== null && !isUnreachable(error);
}

/** Notes the outcome of a query. Returns whether the server is back after it could not be reached. */
export function noteOutcome(error: unknown = null): boolean {
  if (isUnreachable(error)) {
    set({ ...current, reachable: false });
    return false;
  }
  const back = !current.reachable;
  set({ reachable: true, lastAnswerAt: Date.now() });
  return back;
}

/** For a new page or a new test. */
export function resetReachability() {
  set({ reachable: true, lastAnswerAt: null });
}

// The time of the last answer matters only once there is none: no page renders anew for every answer.
const reachable: Reachability = { reachable: true, lastAnswerAt: null };

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** Changes when the server stops answering, and when it is back. */
export function useReachability(): Reachability {
  return useSyncExternalStore(subscribe, () =>
    current.reachable ? reachable : current,
  );
}
