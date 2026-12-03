import { monitorItems } from "../../constants/monitorItems";
import type { Page } from "../../types/Page";
import Icon from "../ui/Icon";

interface SidebarProps {
  page: Page;
  onChange: (page: Page) => void;
  open: boolean;
}

export default function Sidebar({ page, onChange, open }: SidebarProps) {
  return (
    <aside className={`sidebar ${open ? "sidebar--open" : ""}`}>
      <div className="sidebar-section">
        <p className="sidebar-label">Monitor</p>
        {monitorItems.map((item) => (
          <button
            key={item.id}
            className={page === item.id ? "nav-item nav-item--active" : "nav-item"}
            onClick={() => onChange(item.id)}
          >
            <Icon name={item.icon} />
            <span>{item.label}</span>
            {item.badge && <b>{item.badge}</b>}
          </button>
        ))}
      </div>
      <div className="sidebar-section">
        <p className="sidebar-label">Administration</p>
        <button
          className={page === "settings" ? "nav-item nav-item--active" : "nav-item"}
          onClick={() => onChange("settings")}
        >
          <Icon name="settings" />
          <span>Project settings</span>
        </button>
        <button
          className={page === "members" ? "nav-item nav-item--active" : "nav-item"}
          onClick={() => onChange("members")}
        >
          <Icon name="users" />
          <span>Members</span>
        </button>
      </div>
      <div className="sidebar-footer">
        <div className="system-health">
          <span className="health-ring">98</span>
          <div>
            <strong>System health</strong>
            <small>All services operational</small>
          </div>
        </div>
        <small>SCADALattice · v2.14.0</small>
      </div>
    </aside>
  );
}
