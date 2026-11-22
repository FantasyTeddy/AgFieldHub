import { createServer, type Server } from "node:net";

/** A mail the fake server received: recipients and the raw message. */
export interface ReceivedMail {
  to: string[];
  raw: string;
}

/**
 * A mail server for end-to-end tests: speaks just enough unencrypted SMTP for AgFieldHub's MailKit, and keeps every mail.
 */
export class FakeSmtp {
  readonly mails: ReceivedMail[] = [];
  private server: Server | undefined;

  async start(): Promise<number> {
    this.server = createServer((socket) => {
      socket.setEncoding("ascii");
      socket.write("220 fake.example ESMTP\r\n");
      let buffer = "";
      let inData = false;
      let data = "";
      let to: string[] = [];
      socket.on("data", (chunk: string) => {
        buffer += chunk;
        let end: number;
        while ((end = buffer.indexOf("\r\n")) !== -1) {
          const line = buffer.slice(0, end);
          buffer = buffer.slice(end + 2);
          if (inData) {
            if (line === ".") {
              inData = false;
              this.mails.push({ to, raw: data });
              to = [];
              data = "";
              socket.write("250 Queued\r\n");
            } else {
              data += (line.startsWith("..") ? line.slice(1) : line) + "\n";
            }
            continue;
          }
          const command = line.slice(0, 4).toUpperCase();
          if (command === "EHLO") {
            socket.write("250-fake.example\r\n250 AUTH PLAIN\r\n");
          } else if (command === "AUTH") {
            socket.write("235 Authenticated\r\n");
          } else if (command === "RCPT") {
            to.push(
              line
                .slice(line.indexOf(":") + 1)
                .trim()
                .replace(/[<>]/g, ""),
            );
            socket.write("250 OK\r\n");
          } else if (command === "DATA") {
            inData = true;
            socket.write("354 Go ahead\r\n");
          } else if (command === "QUIT") {
            socket.end("221 Bye\r\n");
          } else {
            socket.write("250 OK\r\n");
          }
        }
      });
    });
    return new Promise((resolve) => {
      this.server!.listen(0, "127.0.0.1", () => {
        const address = this.server!.address();
        resolve(
          typeof address === "object" && address !== null ? address.port : 0,
        );
      });
    });
  }

  /** Waits for a mail to the address, and returns it. */
  async mailTo(address: string): Promise<ReceivedMail> {
    for (let attempt = 0; attempt < 100; attempt++) {
      const mail = this.mails.find((candidate) =>
        candidate.to.includes(address),
      );
      if (mail) {
        return mail;
      }
      await new Promise((resolve) => setTimeout(resolve, 100));
    }
    throw new Error(`No mail to ${address} arrived.`);
  }

  stop() {
    this.server?.close();
  }
}
