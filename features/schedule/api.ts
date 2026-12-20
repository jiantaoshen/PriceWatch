import { api } from "@/lib/api";
import { jsonPost } from "@/lib/http";
import type { ScheduleRequest, ScheduleStatus } from "./types";

const endpoint = "/api/scheduler";

export function getSchedule(signal?: AbortSignal) {
  return api<ScheduleStatus>(endpoint, { cache: "no-store", signal });
}

export function updateSchedule(command: ScheduleRequest) {
  return api<ScheduleStatus>(endpoint, { ...jsonPost(command), cache: "no-store" });
}
