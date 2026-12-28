import { useEffect } from "react";
import { useOutletContext } from "react-router";
import type { DeviceInfo } from "../../api/devices.ts";

export interface DevicesContext {
  devices: DeviceInfo[];
  /** On phones, the light page takes the place of the list. */
  alone: boolean;
  /** A new key is shown: until the user is done with it, the list opens no other device. */
  onKeyShown: (shown: boolean) => void;
}

/** What the list of devices shares with the light page beside it. */
export const useDevicesContext = () => useOutletContext<DevicesContext>();

/** Tells the list that the page shows a new key, which is shown only once. */
export function useKeyShown(shown: boolean) {
  const { onKeyShown } = useDevicesContext();
  useEffect(() => {
    onKeyShown(shown);
    return () => onKeyShown(false);
  }, [shown, onKeyShown]);
}
