import Icon from "../ui/Icon";

interface ProcessDiagramProps {
  compact?: boolean;
  editable?: boolean;
  onPumpClick?: () => void;
}

export default function ProcessDiagram({ compact, editable, onPumpClick }: ProcessDiagramProps) {
  return (
    <div className={`process-diagram ${compact ? "process-diagram--compact" : ""}`}>
      <div className="pipe pipe--in" />
      <span className="diagram-label diagram-label--in">INLET · 8.2 m³/h</span>
      <div className={`tank ${editable ? "selected-element" : ""}`}>
        <div className="tank-fill" />
        <span className="tank-name">TANK-01</span>
        <strong>72.4</strong>
        <small>LEVEL %</small>
        {editable && (
          <>
            <i className="handle handle--one" />
            <i className="handle handle--two" />
            <i className="handle handle--three" />
            <i className="handle handle--four" />
          </>
        )}
      </div>
      <button className="pump pump--active" onClick={onPumpClick} aria-label="Pump 01">
        <Icon name="play" size={19} />
      </button>
      <span className="pump-label">P-101 · RUNNING</span>
      <div className="pipe pipe--out" />
      <span className="diagram-label diagram-label--out">OUTLET · 6.5 m³/h</span>
      <div className="pipe pipe--branch" />
      <button className="pump pump--secondary" aria-label="Pump 02">
        <Icon name="play" size={17} />
      </button>
      <span className="valve">⋈</span>
    </div>
  );
}
