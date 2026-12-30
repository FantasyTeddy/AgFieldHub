import { ApiProblem, type ProblemCode } from "../api/client.ts";
import { useErrorText } from "./useErrorText.ts";

/** Problems with the name of a person. */
export const nameProblems = ["InvalidName"] satisfies ProblemCode[];

/** Problems with an email address. */
export const emailProblems = [
  "InvalidEmail",
  "EmailTaken",
] satisfies ProblemCode[];

/** Problems with a new password. */
export const newPasswordProblems = [
  "PasswordTooShort",
  "PasswordTooCommon",
] satisfies ProblemCode[];

export interface InputError {
  error?: string;
  "aria-invalid"?: true;
}

/** The props of an input with a problem. Mantine marks a password input as invalid only for the eye. */
export function inputError(error: string): InputError {
  return { error, "aria-invalid": true };
}

/**
 * Splits the error of a form: a problem with one of the inputs is said at it, everything else above the form. Each input
 * lists the problem codes that belong to it.
 */
export function useFormErrors<Input extends string>(
  error: unknown,
  inputs: Record<Input, readonly ProblemCode[]>,
): { form: unknown; at: (input: Input) => InputError } {
  const errorText = useErrorText();
  const belongsTo = (codes: readonly ProblemCode[]) =>
    error instanceof ApiProblem &&
    codes.some((problem) => problem === error.code);
  const listed = Object.values<readonly ProblemCode[]>(inputs).some(belongsTo);
  return {
    form: listed ? null : error,
    at: (input) =>
      belongsTo(inputs[input]) ? inputError(errorText(error)) : {},
  };
}
