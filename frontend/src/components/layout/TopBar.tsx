import { useState } from "react";
import Icon from "../ui/Icon";
import type { ScadaProject } from "../../models/projects/ScadaProject";

interface TopBarProps {
  theme: string;
  project?: ScadaProject;
  onThemeToggle: () => void;
  onMenuToggle: () => void;
  onNavigate: (page: "projects" | "profile" | "settings" | "login") => void;
}

export default function TopBar({ theme, project, onThemeToggle, onMenuToggle, onNavigate }: TopBarProps) {
  const [profileOpen, setProfileOpen] = useState(false);
  return (
    <header className="topbar">
      <button className="mobile-menu icon-button" onClick={onMenuToggle}>
        <Icon name="grid" />
      </button>
      <button className="brand brand-button" onClick={() => onNavigate("projects")}>
        <div className="brand-mark">
          <span />
          <span />
          <span />
        </div>
        <span>
          SCADA<span>Lattice</span>
        </span>
      </button>
      <div className="project-switcher">
        <span>Projects</span>
        {project && (
          <>
            <Icon name="chevron" size={12} />
            <strong>{project.name}</strong>
            <span className="role-badge">Administrator</span> {/* not only Administrator, connect with the user's role */}
          </>
        )}
      </div>
      <div className="topbar-actions">
        <div className="live-indicator">
          <span /> Live
        </div>
        <button className="icon-button" aria-label="Toggle theme" onClick={onThemeToggle}>
          <Icon name={theme === "dark" ? "sun" : "moon"} />
        </button>
        <div className="profile-wrap">
          <button className="profile-button" onClick={() => setProfileOpen(!profileOpen)}>
            <span className="avatar">AM</span>
            <span className="profile-name">
              <strong>Alex Morgan</strong>
              <small>Systems Admin</small>
            </span>
            <Icon name="chevron" size={14} />
          </button>
          {profileOpen && (
            <div className="profile-menu">
              <button onClick={() => onNavigate("profile")}>Profile</button>
              <button onClick={() => onNavigate("settings")}>Settings</button>
              <hr />
              <button className="logout-button" onClick={() => onNavigate("login")}>Log out</button>
            </div>
          )}
        </div>
      </div>
    </header>
  );
}
