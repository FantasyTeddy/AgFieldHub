import { QueryCache, QueryClient } from "@tanstack/react-query";
import { attentionQuery } from "./attention.ts";
import { setFarmRefusedHandler, setUnauthorizedHandler } from "./client.ts";
import { farmsQuery } from "./farms.ts";
import { noteOutcome, resetReachability } from "./reachability.ts";
import { sessionQuery, withAccount } from "./session.ts";

export function createQueryClient(): QueryClient {
  resetReachability();
  // Everything shown may be old once the server is back.
  const note = (error?: unknown) => {
    if (noteOutcome(error)) {
      void queryClient.invalidateQueries();
    }
  };
  const queryClient: QueryClient = new QueryClient({
    queryCache: new QueryCache({ onSuccess: () => note(), onError: note }),
    defaultOptions: {
      // The server may be on this computer or in the network at home: requests do not wait for the internet.
      queries: {
        retry: 1,
        refetchOnWindowFocus: true,
        refetchOnReconnect: true,
        networkMode: "always",
      },
      mutations: { networkMode: "always" },
    },
  });
  // A request that finds the session ended shows the login page. The session is fetched again, because that also
  // hands out a new antiforgery token: the old one belongs to the ended login and would be refused at the next login.
  setUnauthorizedHandler(() => {
    queryClient.setQueryData(sessionQuery.queryKey, withAccount(null));
    void queryClient.invalidateQueries({ queryKey: sessionQuery.queryKey });
  });
  setFarmRefusedHandler(() => {
    void queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
    void queryClient.invalidateQueries({ queryKey: attentionQuery.queryKey });
  });
  return queryClient;
}
