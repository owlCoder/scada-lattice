import { afterEach, beforeAll, expect, it, vi } from "vitest";
import {
  cleanup,
  fireEvent,
  render,
  screen,
  within,
} from "@testing-library/react";
import AlarmsPage from "./AlarmsPage";
import { describeCondition } from "./describeCondition";
import { levelTag, mockAlarmData, mockRules, mockTagNames } from "./mockAlarms";
import type { AlarmOccurrence } from "./types";

beforeAll(() => {
  HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(cleanup);

const rowOf = (table: string, text: string) =>
  within(screen.getByRole("table", { name: table }))
    .getAllByText(text)[0]
    .closest("tr")!;

async function openActive(props: Parameters<typeof AlarmsPage>[0] = {}) {
  render(<AlarmsPage {...props} />);
  return screen.findByRole("table", { name: "Active alarms" });
}

it("shows the loading state first", async () => {
  render(<AlarmsPage load={() => new Promise(() => {})} />);

  expect(screen.getByRole("status").textContent).toContain("Loading alarms");
});

it("shows an error when the alarms cannot be loaded", async () => {
  render(<AlarmsPage load={() => Promise.reject(new Error("down"))} />);

  expect((await screen.findByRole("alert")).textContent).toContain(
    "Could not load alarms.",
  );
});

it("orders the tabs: rules, active, history", async () => {
  await openActive();

  expect(screen.getAllByRole("tab").map((tab) => tab.textContent)).toEqual([
    "Rules",
    "Active2",
    "History",
  ]);
});

it("lists active alarms with their state, acknowledgement and both times", async () => {
  const table = await openActive();

  expect(
    within(table)
      .getAllByRole("columnheader")
      .map((header) => header.textContent),
  ).toEqual([
    "Rule",
    "Condition",
    "Severity",
    "Priority",
    "State",
    "Acknowledged by",
    "Activated (UTC)",
    "Activated (simulation)",
    "Cleared (UTC)",
  ]);
  expect(within(table).getAllByRole("row")).toHaveLength(4);
  const stale = rowOf("Active alarms", "Level signal stale");
  expect(within(stale).getByText("CLEARED_UNACK")).toBeTruthy();
  expect(within(stale).getByText("0:11:10")).toBeTruthy();
});

it("asks for confirmation, then acknowledges; the alarm stays active", async () => {
  const acknowledge = vi.fn((item: AlarmOccurrence) =>
    Promise.resolve({
      ...item,
      state: "ACTIVE_ACK" as const,
      acknowledgedAt: "2026-12-29T10:00:00Z",
      acknowledgedByUserId: "operator-1",
    }),
  );
  await openActive({ acknowledge });

  fireEvent.click(
    screen.getByRole("button", { name: "Acknowledge Tank level high" }),
  );
  const dialog = screen.getByRole("dialog", { hidden: true });
  expect(acknowledge).not.toHaveBeenCalled();
  fireEvent.click(
    within(dialog).getByRole("button", { name: "Acknowledge", hidden: true }),
  );

  expect(
    (await screen.findByText("Alarm acknowledged.")).closest("[role=status]"),
  ).toBeTruthy();
  expect(acknowledge).toHaveBeenCalledWith(
    expect.objectContaining({ state: "ACTIVE_UNACK" }),
  );
  expect(
    within(rowOf("Active alarms", "operator-1")).getByText("ACTIVE_ACK"),
  ).toBeTruthy();
});

it("cancelling the confirmation changes nothing", async () => {
  const acknowledge = vi.fn();
  await openActive({ acknowledge });

  fireEvent.click(
    screen.getByRole("button", { name: "Acknowledge Tank level high" }),
  );
  fireEvent.click(
    within(screen.getByRole("dialog", { hidden: true })).getByRole("button", {
      name: "Cancel",
      hidden: true,
    }),
  );

  expect(screen.queryByRole("dialog", { hidden: true })).toBeNull();
  expect(acknowledge).not.toHaveBeenCalled();
});

it("shows a rejected acknowledgement as an error, not as success", async () => {
  await openActive({
    acknowledge: () =>
      Promise.reject(new Error("The alarm was already acknowledged.")),
  });

  fireEvent.click(
    screen.getByRole("button", { name: "Acknowledge Tank level high" }),
  );
  fireEvent.click(
    within(screen.getByRole("dialog", { hidden: true })).getByRole("button", {
      name: "Acknowledge",
      hidden: true,
    }),
  );

  expect((await screen.findByRole("alert")).textContent).toContain(
    "The alarm was already acknowledged.",
  );
  expect(screen.queryByText("Alarm acknowledged.")).toBeNull();
});

it("gives a viewer no acknowledge button", async () => {
  await openActive({ permissions: ["ProjectRead"] });

  expect(screen.queryByRole("button", { name: /^Acknowledge/ })).toBeNull();
});

it("searches and filters by severity", async () => {
  const table = await openActive();

  fireEvent.change(screen.getByRole("searchbox"), {
    target: { value: "stale" },
  });
  expect(within(table).getAllByRole("row")).toHaveLength(2);

  fireEvent.change(screen.getByRole("searchbox"), { target: { value: "" } });
  fireEvent.change(screen.getByLabelText("Severity"), {
    target: { value: "WARNING" },
  });
  expect(
    within(screen.getByRole("table", { name: "Active alarms" })).getAllByRole(
      "row",
    ),
  ).toHaveLength(3);
});

it("lists every occurrence in the history", async () => {
  await openActive();
  fireEvent.click(screen.getByRole("tab", { name: "History" }));

  expect(
    within(screen.getByRole("table", { name: "Alarm history" })).getAllByRole(
      "row",
    ),
  ).toHaveLength(mockAlarmData.occurrences.length + 1);
});

it("lists the rules with condition, severity and priority", async () => {
  await openActive();
  fireEvent.click(screen.getByRole("tab", { name: "Rules" }));

  const row = rowOf("Alarm rules", "Tank level high");
  expect(
    within(row).getByText("tank01.level ≥ 85 · clears ≤ 80 · delay 2 s"),
  ).toBeTruthy();
  expect(within(row).getByText("Warning")).toBeTruthy();
});

it("describes quality and group conditions", () => {
  expect(describeCondition(mockRules[1].condition, mockTagNames)).toBe(
    "tank01.level quality STALE",
  );
  expect(
    describeCondition(
      {
        kind: "any",
        conditions: [
          mockRules[1].condition,
          { kind: "quality", tagId: levelTag, qualities: ["BAD"] },
        ],
      },
      mockTagNames,
    ),
  ).toBe("(tank01.level quality STALE) or (tank01.level quality BAD)");
});
