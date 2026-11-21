import { QueryClient } from "@tanstack/react-query";
import { setUnauthorizedHandler } from "./client.ts";
import { sessionQuery, withAccount } from "./session.ts";

export function createQueryClient(): QueryClient {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: 1, refetchOnWindowFocus: true },
    },
  });
  // A request that finds the session ended shows the login page. The session is fetched again, because that also
  // hands out a new antiforgery token: the old one belongs to the ended login and would be refused at the next login.
  setUnauthorizedHandler(() => {
    queryClient.setQueryData(sessionQuery.queryKey, withAccount(null));
    void queryClient.invalidateQueries({ queryKey: sessionQuery.queryKey });
  });
  return queryClient;
}
