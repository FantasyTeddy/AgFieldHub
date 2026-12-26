import { describe, expect, it } from "vitest";
import { exposure } from "./connection.ts";

const of = (address: string) => exposure(new URL(address));

describe("exposure of the connection (OPS-07)", () => {
  it.each([
    "https://fields.example.com",
    "https://192.168.1.10",
    "http://localhost:5080",
    "http://agfieldhub.localhost",
    "http://127.0.0.1:5080",
    "http://127.1.2.3",
    "http://[::1]:5080",
  ])("is none for %s", (address) => {
    expect(of(address)).toBe("none");
  });

  it.each([
    "http://raspberrypi:5080",
    "http://raspberrypi.local",
    "http://raspberrypi.fritz.box",
    "http://server.home.arpa",
    "http://10.0.0.5",
    "http://172.16.0.1",
    "http://172.31.255.1",
    "http://192.168.1.249:5080",
    "http://169.254.3.4",
    "http://100.64.0.1",
    "http://100.127.9.9",
    "http://pi.tail1234.ts.net",
    "http://[fd12:3456::1]:5080",
    "http://[fe80::1]",
  ])("is the own network for %s", (address) => {
    expect(of(address)).toBe("network");
  });

  it.each([
    "http://fields.example.com",
    "http://203.0.113.7:5080",
    "http://172.15.0.1",
    "http://172.32.0.1",
    "http://192.169.1.1",
    "http://100.63.0.1",
    "http://100.128.0.1",
    "http://[2001:db8::1]",
    // Names that only look like a private address or a local name.
    "http://10.example.com",
    "http://192.168.example.com",
    "http://127.0.0.1.example.com",
    "http://localhost.example.com",
    "http://mylocal.com",
    "http://fd.example.com",
  ])("is the internet for %s", (address) => {
    expect(of(address)).toBe("internet");
  });
});
