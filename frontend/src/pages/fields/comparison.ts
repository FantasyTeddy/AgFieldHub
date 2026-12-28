import {
  partKey,
  type ConflictChoice,
  type ConflictPart,
  type FieldConflict,
} from "../../api/conflicts.ts";
import type { FieldState } from "../../api/fields.ts";

/** A part of a field, as the web API names it. Lines without a name have none here and an empty one in the state. */
interface Part {
  part: ConflictPart["part"] | "Field";
  lineName?: string | null;
}

/** Only these parts of a state, to draw them beside another state. Parts the map cannot show are left out. */
export function onlyParts(state: FieldState, parts: Part[]): FieldState {
  return {
    ...state,
    boundary: parts.some((part) => part.part === "Boundary")
      ? state.boundary
      : null,
    guidanceLines: state.guidanceLines.filter((line) =>
      parts.some(
        (part) =>
          part.part === "GuidanceLine" && (part.lineName ?? "") === line.name,
      ),
    ),
  };
}

/** A state with one part taken from another state; a line that the other state does not have is removed. */
function withPart(state: FieldState, part: Part, from: FieldState): FieldState {
  switch (part.part) {
    case "Boundary":
      return { ...state, boundary: from.boundary };
    case "Name":
      return { ...state, name: from.name };
    case "Origin":
      return { ...state, origin: from.origin };
    case "GuidanceLine": {
      const isLine = (line: { name: string }) =>
        line.name === (part.lineName ?? "");
      return {
        ...state,
        guidanceLines: [
          ...state.guidanceLines.filter((line) => !isLine(line)),
          ...from.guidanceLines.filter(isLine),
        ],
      };
    }
    default:
      return state;
  }
}

/**
 * What the map shows for a conflict: the field as it becomes with the choices made so far, and what is left out of it. For
 * a part without a choice, the value in use counts.
 */
export function conflictResult(
  conflict: FieldConflict,
  current: FieldState,
  choices: Record<string, ConflictChoice>,
): { result: FieldState; leftOut: FieldState[] } {
  const states: Record<ConflictChoice, FieldState> = {
    Upload: conflict.upload.state,
    Other: conflict.other.state,
    Current: current,
  };
  let result = current;
  const leftOut: Record<ConflictChoice, Part[]> = {
    Upload: [],
    Other: [],
    Current: [],
  };
  for (const part of conflict.parts) {
    const chosen = choices[partKey(part)] ?? part.inUse;
    result = withPart(result, part, states[chosen]);
    const offered: ConflictChoice[] =
      part.inUse === "Current"
        ? ["Upload", "Other", "Current"]
        : ["Upload", "Other"];
    for (const choice of offered.filter((other) => other !== chosen)) {
      leftOut[choice].push(part);
    }
  }
  return {
    result,
    leftOut: (["Upload", "Other", "Current"] as const)
      .filter((choice) => leftOut[choice].length > 0)
      .map((choice) => onlyParts(states[choice], leftOut[choice])),
  };
}
