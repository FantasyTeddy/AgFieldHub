import {
  useQuery,
  useQueryClient,
  useSuspenseQuery,
} from "@tanstack/react-query";
import { notifications } from "@mantine/notifications";
import { useEffect, useMemo, useRef, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { useMatch } from "react-router";
import { attentionQuery } from "../api/attention.ts";
import {
  FarmContext,
  farmsQuery,
  useFarmName,
  type Farm,
} from "../api/farms.ts";
import { sessionQuery, useRequiredAccount } from "../api/session.ts";
import { lastFarm } from "./lastFarm.ts";

/**
 * Says that the user is no longer a member of a farm that was in the list before (FRM-04), or that it was deleted (FRM-08). The list can also be that of
 * someone else, who logged in in another tab: the server is asked first who is logged in.
 */
function useFarewell(farms: Farm[]) {
  const { t } = useTranslation();
  const nameOf = useFarmName();
  const queryClient = useQueryClient();
  const { id: userId } = useRequiredAccount();
  const before = useRef(farms);
  useEffect(() => {
    const gone = before.current.filter(
      ({ id }) => !farms.some((farm) => farm.id === id),
    );
    before.current = farms;
    if (gone.length === 0) {
      return;
    }
    const say = async () => {
      const { account } = await queryClient.fetchQuery({
        ...sessionQuery,
        staleTime: 0,
      });
      if (account?.id === userId) {
        for (const { name, deletion } of gone) {
          notifications.show({
            message: t(deletion ? "farm.deletion.gone" : "farm.members.gone", {
              farm: nameOf(name),
            }),
          });
        }
      }
    };
    // Without an answer, it is not known whose farms these are.
    say().catch(() => {});
  });
}

/**
 * Knows which farm is open (FRM-06): that of the address, so that browser tabs can show different ones. On pages outside of
 * a farm, it is the last one; without that, the one the user joined first.
 */
export function FarmPlaceProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const { data: farms } = useSuspenseQuery(farmsQuery);
  const opened = useMatch("/farms/:farmId/*")?.params.farmId;
  const find = (id: string | null | undefined) =>
    farms.find((farm) => farm.id === id);
  const farm = find(opened) ?? find(lastFarm()) ?? farms[0] ?? null;

  useFarewell(farms);

  // The bell asks regularly, and names the farms with the user's role and whether they are to be deleted. When it knows others, someone changed them: in
  // another tab, or an owner.
  const { data: attention } = useQuery(attentionQuery);
  const known = JSON.stringify(
    farms.map(({ id, name, role, deletion }) => [id, name, role, !!deletion]),
  );
  const seen =
    attention &&
    JSON.stringify(
      attention.farms.map(({ farmId, farmName, role, locked }) => [
        farmId,
        farmName,
        role,
        locked,
      ]),
    );
  useEffect(() => {
    if (seen !== undefined && seen !== known) {
      void queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
    }
  }, [seen, known, queryClient]);

  const place = useMemo(() => ({ farms, farm }), [farms, farm]);
  return <FarmContext value={place}>{children}</FarmContext>;
}
