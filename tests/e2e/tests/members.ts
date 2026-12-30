import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import type { User } from "./fixtures.ts";

/** The present time as the server stores it: in units of 100 ns since the year 1. */
function ticksNow() {
  return BigInt(Date.now()) * 10_000n + 621_355_968_000_000_000n;
}

/**
 * Makes someone a member of the farm of the owner, in the database of the server. People will join with an invitation
 * (FRM-03).
 */
export function addMember(owner: User, member: User) {
  const database = new DatabaseSync(
    join(process.env.AGFIELDHUB_E2E_DATA_FOLDER!, "agfieldhub.db"),
    { timeout: 10_000 },
  );
  try {
    const { changes } = database
      .prepare(
        `INSERT INTO FarmMembers (FarmId, UserId, Role, JoinedAt)
         SELECT own.FarmId, person.Id, 'Member', ?
         FROM FarmMembers own
         JOIN AspNetUsers owner ON owner.Id = own.UserId AND owner.Email = ?
         JOIN AspNetUsers person ON person.Email = ?`,
      )
      .run(ticksNow(), owner.email, member.email);
    if (changes !== 1) {
      throw new Error("The member was not added.");
    }
  } finally {
    database.close();
  }
}
