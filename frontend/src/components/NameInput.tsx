import { TextInput } from "@mantine/core";
import { useTranslation } from "react-i18next";
import type { InputError } from "./useFormErrors.ts";

/** The name of the person, which every account has (FRM-07). */
export function NameInput({
  value,
  onChange,
  problem,
  help = true,
}: {
  value: string;
  onChange: (value: string) => void;
  problem: InputError;
  /** Says who sees the name; off where the page says it elsewhere. */
  help?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <TextInput
      label={t("name.label")}
      {...problem}
      description={help ? t("name.help") : undefined}
      autoComplete="name"
      maxLength={100}
      required
      value={value}
      onChange={(event) => onChange(event.currentTarget.value)}
    />
  );
}
