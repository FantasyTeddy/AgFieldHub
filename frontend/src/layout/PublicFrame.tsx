import { Center, Flex } from "@mantine/core";
import type { ReactNode } from "react";
import { LegalLinks } from "../components/LegalLinks.tsx";

/** The frame of the pages without login: the content in the middle, the legal links below it (ACC-10). */
export function PublicFrame({ children }: { children: ReactNode }) {
  return (
    <Flex direction="column" mih="100vh" bg="var(--app-ground)">
      <Center component="main" p="md" flex={1}>
        {children}
      </Center>
      <LegalLinks />
    </Flex>
  );
}
