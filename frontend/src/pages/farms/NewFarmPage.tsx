import { Button, Group, Stack } from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { farmPath, useCreateFarm, useFarmPlace } from "../../api/farms.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Page } from "../../components/Page.tsx";
import { nameProblems, useFormErrors } from "../../components/useFormErrors.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { FarmNameInput } from "./FarmNameInput.tsx";

/** Creates a farm (FRM-01). Someone who is in no farm sees this page at every address of a farm. */
export function NewFarmPage() {
  const { t } = useTranslation();
  const { farm } = useFarmPlace();
  const navigate = useNavigate();
  const create = useCreateFarm();
  const errors = useFormErrors(create.error, { name: nameProblems });
  const [name, setName] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    create.mutate(name, {
      onSuccess: (created) => void navigate(farmPath(created.id, "/")),
    });
  }

  return (
    <Page
      title={farm ? t("farm.new.title") : t("farm.none.title")}
      description={farm ? t("farm.new.text") : t("farm.none.text")}
    >
      <StageMap label={t("fields.mapLabel")} legend={[]} />
      <form onSubmit={submit} noValidate>
        <Stack>
          <ErrorAlert error={errors.form} />
          <FarmNameInput
            value={name}
            onChange={setName}
            problem={errors.at("name")}
          />
          <Group gap="xs">
            <Button type="submit" loading={create.isPending}>
              {t("farm.new.create")}
            </Button>
            {farm && (
              <Button
                component={Link}
                to={farmPath(farm.id, "/")}
                variant="default"
              >
                {t("app.cancel")}
              </Button>
            )}
          </Group>
        </Stack>
      </form>
    </Page>
  );
}
