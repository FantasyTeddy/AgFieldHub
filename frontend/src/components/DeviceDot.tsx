import classes from "./DeviceDot.module.css";

/** Whether a device has ever connected: a filled dot, or a ring. The text beside it says it in words. */
export function DeviceDot({ connected }: { connected: boolean }) {
  return (
    <span
      className={classes.dot}
      data-connected={connected || undefined}
      aria-hidden
    />
  );
}
