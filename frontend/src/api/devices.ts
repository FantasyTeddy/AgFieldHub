import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ensureOk, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type DeviceInfo = components["schemas"]["DeviceInfo"];
export type NewDeviceInfo = components["schemas"]["NewDeviceInfo"];

export const devicesQuery = queryOptions({
  queryKey: ["devices"],
  queryFn: async () => unwrap(await api.GET("/app/api/devices")),
});

export function deviceQuery(id: string) {
  return queryOptions({
    queryKey: ["devices", id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/devices/{id}", { params: { path: { id } } }),
      ),
  });
}

/** What a device did last (DEV-06). Below the fields' key, so that a change of a field refreshes it. */
export function deviceActivityQuery(id: string) {
  return queryOptions({
    queryKey: ["fields", "deviceActivity", id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/devices/{id}/activity", {
          params: { path: { id } },
        }),
      ),
  });
}

function useUpdateDevice() {
  const queryClient = useQueryClient();
  return (device: DeviceInfo) => {
    queryClient.setQueryData(deviceQuery(device.id).queryKey, device);
    void queryClient.invalidateQueries({
      queryKey: devicesQuery.queryKey,
      exact: true,
    });
    // The dashboard lists the devices.
    void queryClient.invalidateQueries({ queryKey: ["fields", "dashboard"] });
  };
}

export function useCreateDevice() {
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(await api.POST("/app/api/devices", { body: { name } })),
    onSuccess: (created) => update(created.device),
  });
}

export function useRenameDevice(id: string) {
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(
        await api.PUT("/app/api/devices/{id}/name", {
          params: { path: { id } },
          body: { name },
        }),
      ),
    onSuccess: update,
  });
}

export function useRevokeDevice(id: string) {
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/devices/{id}/revoke", {
          params: { path: { id } },
        }),
      ),
    onSuccess: update,
  });
}

/** Deletes a device that never sent anything (DEV-01). */
export function useDeleteDevice(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.DELETE("/app/api/devices/{id}", { params: { path: { id } } }),
      ),
    onSuccess: () => {
      queryClient.setQueryData(devicesQuery.queryKey, (devices) =>
        devices?.filter((device) => device.id !== id),
      );
    },
    // After a failure too: the device may have sent something since the page was loaded.
    onSettled: () => {
      void queryClient.invalidateQueries({
        queryKey: devicesQuery.queryKey,
        exact: true,
      });
      // The dashboard lists the devices.
      void queryClient.invalidateQueries({ queryKey: ["fields", "dashboard"] });
    },
  });
}

export function useReplaceKey(id: string) {
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/devices/{id}/key", {
          params: { path: { id } },
        }),
      ),
    onSuccess: (replaced) => update(replaced.device),
  });
}
