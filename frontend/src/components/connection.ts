/** Who can read what is sent to the server: nobody, others in the same network, or anyone on the way through the internet. */
export type Exposure = "none" | "network" | "internet";

/** Whether the address leads to the computer the browser runs on. */
export function isThisComputer(hostname: string): boolean {
  return (
    hostname === "localhost" ||
    hostname.endsWith(".localhost") ||
    hostname === "[::1]" ||
    ipv4(hostname)?.[0] === 127
  );
}

/**
 * Judges the connection by the address in the browser, the only thing known here (OPS-07). A VPN is recognized by its
 * addresses; with an ordinary domain name, it looks like the internet.
 */
export function exposure({
  protocol,
  hostname,
}: {
  protocol: string;
  hostname: string;
}): Exposure {
  if (protocol === "https:" || isThisComputer(hostname)) {
    return "none";
  }
  return isOwnNetwork(hostname) ? "network" : "internet";
}

/** Names that home routers give, and those of Tailscale. */
const ownNames =
  /\.(local|lan|home|internal|intranet|home\.arpa|fritz\.box|ts\.net)$/;

function isOwnNetwork(hostname: string): boolean {
  if (hostname.startsWith("[")) {
    // fc00::/7 and fe80::/10
    return /^\[(f[cd]|fe[89ab])/.test(hostname);
  }
  const address = ipv4(hostname);
  if (address) {
    const [a, b] = address;
    return (
      a === 10 ||
      (a === 172 && b >= 16 && b <= 31) ||
      (a === 192 && b === 168) ||
      (a === 169 && b === 254) ||
      // 100.64.0.0/10, used by VPNs such as Tailscale
      (a === 100 && b >= 64 && b <= 127)
    );
  }
  // A name without a dot, such as raspberrypi, exists only in the own network.
  return !hostname.includes(".") || ownNames.test(hostname);
}

function ipv4(hostname: string): number[] | null {
  return /^\d+\.\d+\.\d+\.\d+$/.test(hostname)
    ? hostname.split(".").map(Number)
    : null;
}
