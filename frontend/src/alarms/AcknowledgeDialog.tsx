import { useEffect, useId, useRef } from "react";
import type { AlarmOccurrence } from "./types";

type Props = {
  occurrence: AlarmOccurrence;
  ruleName: string;
  onCancel: () => void;
  onConfirm: () => void;
};

export default function AcknowledgeDialog({
  occurrence,
  ruleName,
  onCancel,
  onConfirm,
}: Props) {
  const title = useId();
  const description = useId();
  const dialog = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const element = dialog.current!;
    element.showModal();
    return () => element.close();
  }, []);

  return (
    <dialog
      className="alarms-dialog"
      ref={dialog}
      aria-labelledby={title}
      aria-describedby={description}
      onCancel={(event) => {
        event.preventDefault();
        onCancel();
      }}
    >
      <h2 id={title}>Acknowledge alarm?</h2>
      <p id={description}>
        {ruleName} · state {occurrence.state}. Acknowledging does not mean the
        process is back in range.
      </p>
      <div className="alarms-dialog-actions">
        <button type="button" className="button" onClick={onCancel} autoFocus>
          Cancel
        </button>
        <button
          type="button"
          className="button button--primary"
          onClick={onConfirm}
        >
          Acknowledge
        </button>
      </div>
    </dialog>
  );
}
