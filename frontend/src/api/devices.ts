import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ensureOk, unwrap } from "./client.ts";
import { dashboardQuery } from "./dashboard.ts";
import { useFarmId } from "./farms.ts";
import type { components } from "./schema.ts";

export type DeviceInfo = components["schemas"]["DeviceInfo"];
export type NewDeviceInfo = components["schemas"]["NewDeviceInfo"];

export function devicesQuery(farmId: string) {
  return queryOptions({
    queryKey: ["devices", farmId],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/devices", {
          params: { path: { farmId } },
        }),
      ),
  });
}

export function deviceQuery(farmId: string, id: string) {
  return queryOptions({
    queryKey: ["devices", farmId, id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/devices/{id}", {
          params: { path: { farmId, id } },
        }),
      ),
  });
}

/** What a device did last (DEV-06). Below the fields' key, so that a change of a field refreshes it. */
export function deviceActivityQuery(farmId: string, id: string) {
  return queryOptions({
    queryKey: ["fields", farmId, "deviceActivity", id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/devices/{id}/activity", {
          params: { path: { farmId, id } },
        }),
      ),
  });
}

function useUpdateDevice() {
  const farmId = useFarmId();
  const queryClient = useQueryClient();
  return (device: DeviceInfo) => {
    queryClient.setQueryData(deviceQuery(farmId, device.id).queryKey, device);
    void queryClient.invalidateQueries({
      queryKey: devicesQuery(farmId).queryKey,
      exact: true,
    });
    // The dashboard lists the devices.
    void queryClient.invalidateQueries({
      queryKey: dashboardQuery(farmId).queryKey,
    });
  };
}

export function useCreateDevice() {
  const farmId = useFarmId();
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/devices", {
          params: { path: { farmId } },
          body: { name },
        }),
      ),
    onSuccess: (created) => update(created.device),
  });
}

export function useRenameDevice(id: string) {
  const farmId = useFarmId();
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(
        await api.PUT("/app/api/farms/{farmId}/devices/{id}/name", {
          params: { path: { farmId, id } },
          body: { name },
        }),
      ),
    onSuccess: update,
  });
}

export function useRevokeDevice(id: string) {
  const farmId = useFarmId();
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/devices/{id}/revoke", {
          params: { path: { farmId, id } },
        }),
      ),
    onSuccess: update,
  });
}

/** Deletes a device that never sent anything (DEV-01). */
export function useDeleteDevice(id: string) {
  const farmId = useFarmId();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.DELETE("/app/api/farms/{farmId}/devices/{id}", {
          params: { path: { farmId, id } },
        }),
      ),
    onSuccess: () => {
      queryClient.setQueryData(devicesQuery(farmId).queryKey, (devices) =>
        devices?.filter((device) => device.id !== id),
      );
    },
    // After a failure too: the device may have sent something since the page was loaded.
    onSettled: () => {
      void queryClient.invalidateQueries({
        queryKey: devicesQuery(farmId).queryKey,
        exact: true,
      });
      // The dashboard lists the devices.
      void queryClient.invalidateQueries({
        queryKey: dashboardQuery(farmId).queryKey,
      });
    },
  });
}

export function useReplaceKey(id: string) {
  const farmId = useFarmId();
  const update = useUpdateDevice();
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/devices/{id}/key", {
          params: { path: { farmId, id } },
        }),
      ),
    onSuccess: (replaced) => update(replaced.device),
  });
}
