"use server";

// A sample notification must not create a price-alert event in SQLite.
import { execFile } from "node:child_process";
import path from "node:path";
import { promisify } from "node:util";
import { redirect } from "next/navigation";

const exec = promisify(execFile);

export async function testNotificationAction() {
  let status = "sent";

  try {
    await exec(
      path.join(process.cwd(), "scheduler", "bin", "Release", "net10.0", "ScheduleManager.exe"),
      ["notification-test"],
      {
        cwd: process.cwd(),
        timeout: 30_000,
        encoding: "utf8",
        windowsHide: true,
      },
    );
  } catch (error) {
    console.error(
      "Windows notification test failed:",
      error instanceof Error ? error.message : "unknown",
    );
    status = "error";
  }

  redirect(`/notifications?message=${status}`);
}
