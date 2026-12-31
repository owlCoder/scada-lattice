import { useEffect, useState } from "react";
import Icon from "../components/ui/Icon";
import type { Permission } from "../auth/access";
import AcknowledgeDialog from "./AcknowledgeDialog";
import { describeCondition } from "./describeCondition";
import { mockAlarmData, mockTagNames } from "./mockAlarms";
import type {
  AlarmData,
  AlarmOccurrence,
  AlarmRule,
  AlarmSeverity,
  AlarmState,
} from "./types";
import "./AlarmsPage.css";

type Tab = "rules" | "active" | "history";

const severities: Record<AlarmSeverity, { label: string; tone: string }> = {
  INFO: { label: "Info", tone: "" },
  WARNING: { label: "Warning", tone: "warning" },
  MAJOR: { label: "Major", tone: "critical" },
  CRITICAL: { label: "Critical", tone: "critical" },
};

const stateClass: Record<AlarmState, string> = {
  ACTIVE_UNACK: "status status--active-unack",
  ACTIVE_ACK: "status status--active-ack",
  CLEARED_UNACK: "status alarms-status--cleared-unack",
  CLEARED_ACK: "status status--cleared-ack",
};

const needsAck = (state: AlarmState) =>
  state === "ACTIVE_UNACK" || state === "CLEARED_UNACK";

const utc = new Intl.DateTimeFormat("en-GB", {
  month: "short",
  day: "2-digit",
  hour: "2-digit",
  minute: "2-digit",
  second: "2-digit",
  hourCycle: "h23",
  timeZone: "UTC",
});

function acknowledgeLocally(
  occurrence: AlarmOccurrence,
): Promise<AlarmOccurrence> {
  const state: AlarmState =
    occurrence.state === "ACTIVE_UNACK" ? "ACTIVE_ACK" : "CLEARED_ACK";
  return Promise.resolve({
    ...occurrence,
    state,
    acknowledgedAt: new Date().toISOString(),
    acknowledgedByUserId: "you",
  });
}

const loadMock = () => Promise.resolve(mockAlarmData);

type AlarmsPageProps = {
  load?: () => Promise<AlarmData>;
  acknowledge?: (occurrence: AlarmOccurrence) => Promise<AlarmOccurrence>;
  permissions?: Permission[];
};

export default function AlarmsPage({
  load = loadMock,
  acknowledge = acknowledgeLocally,
  permissions = ["ProjectRead", "AlarmAck"],
}: AlarmsPageProps) {
  const [data, setData] = useState<AlarmData>();
  const [loadError, setLoadError] = useState<string>();
  const [tab, setTab] = useState<Tab>("active");
  const [search, setSearch] = useState("");
  const [severity, setSeverity] = useState<AlarmSeverity | "">("");
  const [confirming, setConfirming] = useState<AlarmOccurrence>();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{
    kind: "success" | "error";
    text: string;
  }>();

  useEffect(() => {
    let current = true;
    load()
      .then((result) => {
        if (current) setData(result);
      })
      .catch(() => {
        if (current) setLoadError("Could not load alarms.");
      });
    return () => {
      current = false;
    };
  }, [load]);

  const canAcknowledge = permissions.includes("AlarmAck");

  if (loadError) {
    return (
      <Frame>
        <div className="inline-error" role="alert">
          <Icon name="warning" size={14} />
          <span>{loadError}</span>
        </div>
      </Frame>
    );
  }
  if (!data) {
    return (
      <Frame>
        <div className="empty-state" role="status">
          <h2>Loading alarms…</h2>
        </div>
      </Frame>
    );
  }

  const ruleName = (ruleId: string) =>
    data.rules.find((rule) => rule.id === ruleId)?.name ?? ruleId;
  const matches = (name: string, itemSeverity: AlarmSeverity) =>
    name.toLowerCase().includes(search.trim().toLowerCase()) &&
    (severity === "" || itemSeverity === severity);

  const rules = data.rules.filter((rule) => matches(rule.name, rule.severity));
  const occurrences = data.occurrences
    .filter((item) => tab === "history" || item.state !== "CLEARED_ACK")
    .filter((item) => matches(ruleName(item.alarmRuleId), item.severity))
    .sort((a, b) => b.activatedAt.localeCompare(a.activatedAt));
  const waiting = data.occurrences.filter((item) =>
    needsAck(item.state),
  ).length;

  async function onConfirm(occurrence: AlarmOccurrence) {
    setConfirming(undefined);
    setBusy(true);
    setMessage(undefined);
    try {
      const updated = await acknowledge(occurrence);
      setData(
        (current) =>
          current && {
            ...current,
            occurrences: current.occurrences.map((item) =>
              item.id === updated.id ? updated : item,
            ),
          },
      );
      setMessage({ kind: "success", text: "Alarm acknowledged." });
    } catch (failure) {
      setMessage({
        kind: "error",
        text:
          failure instanceof Error && failure.message
            ? failure.message
            : "Could not acknowledge the alarm.",
      });
    } finally {
      setBusy(false);
    }
  }

  return (
    <Frame>
      <div className="tabs" role="tablist" aria-label="Alarm views">
        <TabButton id="rules" current={tab} onSelect={setTab}>
          Rules
        </TabButton>
        <TabButton id="active" current={tab} onSelect={setTab}>
          Active
          {waiting > 0 && (
            <b aria-label={waiting + " waiting for acknowledgement"}>
              {waiting}
            </b>
          )}
        </TabButton>
        <TabButton id="history" current={tab} onSelect={setTab}>
          History
        </TabButton>
      </div>

      <div
        className="toolbar alarms-toolbar"
        role="search"
        aria-label="Filter alarms"
      >
        <label className="field">
          <span>Search</span>
          <input
            type="search"
            value={search}
            placeholder="Rule name"
            onChange={(event) => setSearch(event.target.value)}
          />
        </label>
        <label className="field">
          <span>Severity</span>
          <select
            value={severity}
            onChange={(event) =>
              setSeverity(event.target.value as AlarmSeverity | "")
            }
          >
            <option value="">All</option>
            {Object.entries(severities).map(([value, { label }]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </label>
      </div>

      {message &&
        (message.kind === "success" ? (
          <div className="alarms-success" role="status">
            <Icon name="check" size={14} />
            <span>{message.text}</span>
          </div>
        ) : (
          <div className="inline-error" role="alert">
            <Icon name="warning" size={14} />
            <span>{message.text}</span>
          </div>
        ))}

      {tab === "rules" ? (
        <RulesTable rules={rules} />
      ) : occurrences.length === 0 ? (
        <div className="empty-state" role="status">
          <div className="empty-icon">
            <Icon name="bell" size={24} />
          </div>
          <h2>
            {tab === "active" ? "No active alarms" : "No alarms in the history"}
          </h2>
        </div>
      ) : (
        <div className="table-card">
          <table
            aria-label={tab === "active" ? "Active alarms" : "Alarm history"}
          >
            <thead>
              <tr>
                <th>Rule</th>
                <th>Condition</th>
                <th>Severity</th>
                <th>Priority</th>
                <th>State</th>
                <th>Acknowledged by</th>
                <th>Activated (UTC)</th>
                <th>Activated (simulation)</th>
                <th>Cleared (UTC)</th>
              </tr>
            </thead>
            <tbody>
              {occurrences.map((item) => (
                <tr key={item.id}>
                  <td>
                    <strong>{ruleName(item.alarmRuleId)}</strong>
                  </td>
                  <td className="mono alarms-condition">
                    {describeCondition(item.conditionSnapshot, mockTagNames)}
                  </td>
                  <td>
                    <SeverityLabel severity={item.severity} />
                  </td>
                  <td>{item.priority}</td>
                  <td>
                    <span className={stateClass[item.state]}>{item.state}</span>
                  </td>
                  <td>
                    {item.acknowledgedByUserId ? (
                      <>
                        {item.acknowledgedByUserId}
                        <small className="mono">
                          {formatUtc(item.acknowledgedAt)}
                        </small>
                      </>
                    ) : canAcknowledge && needsAck(item.state) ? (
                      <button
                        type="button"
                        className="button button--compact"
                        disabled={busy}
                        aria-label={"Acknowledge " + ruleName(item.alarmRuleId)}
                        onClick={() => setConfirming(item)}
                      >
                        <Icon name="check" size={12} />
                        Acknowledge
                      </button>
                    ) : (
                      <span className="muted">—</span>
                    )}
                  </td>
                  <td className="mono">{formatUtc(item.activatedAt)}</td>
                  <td className="mono">
                    {formatSimulation(
                      item.triggerContext[0]?.simulatedAtSeconds,
                    )}
                  </td>
                  <td className="mono">{formatUtc(item.clearedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {confirming && (
        <AcknowledgeDialog
          occurrence={confirming}
          ruleName={ruleName(confirming.alarmRuleId)}
          onCancel={() => setConfirming(undefined)}
          onConfirm={() => onConfirm(confirming)}
        />
      )}
    </Frame>
  );
}

function Frame({ children }: { children: React.ReactNode }) {
  return (
    <div className="alarms-page">
      <div className="page-heading">
        <div>
          <span className="overline">Alarm management</span>
          <h1>Alarms</h1>
          <p>
            Acknowledging an alarm does not mean the process is back in range.
          </p>
        </div>
      </div>
      {children}
    </div>
  );
}

type TabButtonProps = {
  id: Tab;
  current: Tab;
  onSelect: (tab: Tab) => void;
  children: React.ReactNode;
};

function TabButton({ id, current, onSelect, children }: TabButtonProps) {
  return (
    <button
      type="button"
      role="tab"
      aria-selected={id === current}
      className={id === current ? "tab tab--active" : "tab"}
      onClick={() => onSelect(id)}
    >
      {children}
    </button>
  );
}

function SeverityLabel({ severity }: { severity: AlarmSeverity }) {
  const { label, tone } = severities[severity];
  return (
    <span className="alarms-severity">
      <span
        className={tone ? "priority-bar priority-bar--" + tone : "priority-bar"}
        aria-hidden="true"
      />
      <span className={tone ? "status status--" + tone : "status"}>
        {label}
      </span>
    </span>
  );
}

function RulesTable({ rules }: { rules: AlarmRule[] }) {
  if (rules.length === 0) {
    return (
      <div className="empty-state" role="status">
        <h2>No alarm rules</h2>
      </div>
    );
  }
  return (
    <div className="table-card">
      <table aria-label="Alarm rules">
        <thead>
          <tr>
            <th>Rule</th>
            <th>Condition</th>
            <th>Severity</th>
            <th>Priority</th>
          </tr>
        </thead>
        <tbody>
          {rules.map((rule) => (
            <tr key={rule.id}>
              <td>
                <strong>{rule.name}</strong>
              </td>
              <td className="mono">
                {describeCondition(rule.condition, mockTagNames)}
              </td>
              <td>
                <SeverityLabel severity={rule.severity} />
              </td>
              <td>{rule.priority}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function formatUtc(value: string | null) {
  return value ? utc.format(new Date(value)) : "—";
}

function formatSimulation(seconds: number | undefined) {
  if (seconds === undefined) return "—";
  const h = Math.floor(seconds / 3600);
  const m = Math.floor((seconds % 3600) / 60)
    .toString()
    .padStart(2, "0");
  const s = Math.floor(seconds % 60)
    .toString()
    .padStart(2, "0");
  return `${h}:${m}:${s}`;
}
