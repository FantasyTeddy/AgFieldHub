import { QueryClient } from "@tanstack/react-query";
import { setUnauthorizedHandler } from "./client.ts";
import { sessionQuery } from "./session.ts";

export function createQueryClient(): QueryClient {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: 1, refetchOnWindowFocus: true },
    },
  });
  // A request that finds the session ended shows the login page.
  setUnauthorizedHandler(() =>
    queryClient.setQueryData(sessionQuery.queryKey, { account: null }),
  );
  return queryClient;
}
