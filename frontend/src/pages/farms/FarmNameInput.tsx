import { TextInput } from "@mantine/core";
import { useTranslation } from "react-i18next";
import type { InputError } from "../../components/useFormErrors.ts";

/** The name of a farm (FRM-01). */
export function FarmNameInput({
  value,
  onChange,
  problem,
  placeholder,
  help,
}: {
  value: string;
  onChange: (value: string) => void;
  problem: InputError;
  placeholder?: string;
  help?: string;
}) {
  const { t } = useTranslation();
  return (
    <TextInput
      label={t("farm.name")}
      {...problem}
      description={help}
      placeholder={placeholder}
      autoComplete="off"
      maxLength={100}
      required
      value={value}
      onChange={(event) => onChange(event.currentTarget.value)}
    />
  );
}
