import type { Page } from "../types/Page";

export const monitorItems: { id: Page; label: string; icon: string; badge?: number }[] = [
  { id: "overview", label: "Overview", icon: "grid" },
  { id: "processes", label: "Processes", icon: "layers" },
  { id: "commands", label: "Commands", icon: "play" },
  { id: "signals", label: "Signals", icon: "signal" },
  { id: "hmi-editor", label: "HMI Editor", icon: "edit" },
  { id: "hmi-runtime", label: "HMI Runtime", icon: "play" },
  { id: "trends", label: "Trends", icon: "chart" },
  { id: "alarms", label: "Alarms", icon: "bell", badge: 3 },
  { id: "events", label: "Events & Security", icon: "shield" },
  { id: "scenarios", label: "Scenarios", icon: "activity" },
];
