import { useMemo, useState } from "react";
import Icon from "../components/ui/Icon";
import StatCard from "../components/ui/StatCard";
import Modal from "../components/ui/Modal";
import { projects } from "../data/mockData";
import type { ScadaProject } from "../models/projects/ScadaProject";

interface AllProjectPageProps {
    onOpenProject: () => void;
    setSelectedProject: (project: ScadaProject) => void;
}

export default function AllProjectPage({ onOpenProject, setSelectedProject }: AllProjectPageProps) {
    const [query, setQuery] = useState("");
    const [newProject, setNewProject] = useState(false);
    const [copyProject, setCopyProject] = useState(false);

    const shown = useMemo(
        () => projects.filter((project) => project.name.toLowerCase().includes(query.toLowerCase())),
        [query],
    );

    return (
        <>
            <div className="page-heading">
                <div>
                    <p className="overline">Your workspace</p>
                    <h1>Projects</h1>
                    <p>Your industrial processes, connected in one place.</p>
                </div>
                <div className="heading-actions">
                    <button className="button button--secondary">
                        <Icon name="upload" /> Import
                    </button>
                    <button className="button button--primary" onClick={() => setNewProject(true)}>
                        <Icon name="plus" /> New project
                    </button>
                </div>
            </div>
            <section className="stats-grid">
                <StatCard label="Total projects" value="06" detail="Across your workspace" icon="grid" />
                <StatCard label="Running instances" value="12" detail="4 projects online" icon="activity" tone="green" />
                <StatCard label="Active alarms" value="07" detail="3 require attention" icon="bell" tone="red" />
                <StatCard label="Events today" value="1,284" detail="+8.4% from yesterday" icon="shield" tone="purple" />
            </section>
            <div className="toolbar">
                <label className="search">
                    <Icon name="search" />
                    <input
                        value={query}
                        onChange={(event) => setQuery(event.target.value)}
                        placeholder="Search projects..."
                    />
                </label>
                <button className="button button--secondary">My role: All</button>
                <button className="button button--secondary">Status: All</button>
                <button className="button button--secondary">Sort: Last modified</button>
                <span className="toolbar-count">{shown.length} projects</span>
            </div>
            <section className="project-grid">
                {shown.map((project, index) => (
                    <article className="project-card" key={project.id} onClick={() => { onOpenProject(); setSelectedProject(project); }}>
                        <div className="project-card-head">
                            <div className="project-icon">
                                <Icon name="activity" />
                            </div>
                            <span className={`project-online ${index === 2 ? "project-online--idle" : ""}`}>
                                {index === 2 ? "Paused" : "Online"}
                            </span>
                            <button
                                className="icon-button"
                                onClick={(event) => {
                                    event.stopPropagation();
                                    setCopyProject(true);
                                }}
                            >
                                <Icon name="more" />
                            </button>
                        </div>
                        <h2>{project.name}</h2>
                        <p>{project.description}</p>
                        <span className="role-badge">{project.role}</span>
                        <div className="project-metrics">
                            <span>
                                <strong>{project.instances}</strong> Instances
                            </span>
                            <span>
                                <strong>{project.screens}</strong> Screens
                            </span>
                            <span className={project.alarms ? "metric-alarm" : ""}>
                                <strong>{project.alarms}</strong> Active alarms
                            </span>
                        </div>
                        <footer>
                            <span>Config {project.configVersion}</span>
                            <span>{project.updatedAt}</span>
                        </footer>
                    </article>
                ))}
            </section>
            <Modal
                open={newProject}
                onClose={() => setNewProject(false)}
                title="Create new project"
                description="Start a new industrial monitoring workspace."
            >
                <form
                    className="modal-form"
                    onSubmit={(e) => {
                        e.preventDefault();
                        setNewProject(false);
                        onOpenProject();
                    }}
                >
                    <label className="field">
                        <span>Project name</span>
                        <input autoFocus placeholder="e.g. South Plant" />
                    </label>
                    <label className="field">
                        <span>Description</span>
                        <textarea placeholder="What will this project monitor?" />
                    </label>
                    <div className="modal-actions">
                        <button
                            type="button"
                            className="button button--secondary"
                            onClick={() => setNewProject(false)}
                        >
                            Cancel
                        </button>
                        <button className="button button--primary">Create project</button>
                    </div>
                </form>
            </Modal>
            <Modal
                open={copyProject}
                onClose={() => setCopyProject(false)}
                title="Copy project"
                description="Configuration, screens and rules will be duplicated."
            >
                <form
                    className="modal-form"
                    onSubmit={(e) => {
                        e.preventDefault();
                        setCopyProject(false);
                    }}
                >
                    <label className="field">
                        <span>New project name</span>
                        <input defaultValue="North Plant — Copy" />
                    </label>
                    <label className="check-row">
                        <input type="checkbox" defaultChecked /> Include historical configuration
                    </label>
                    <div className="modal-actions">
                        <button
                            type="button"
                            className="button button--secondary"
                            onClick={() => setCopyProject(false)}
                        >
                            Cancel
                        </button>
                        <button className="button button--primary">Copy project</button>
                    </div>
                </form>
            </Modal>
        </>
    );
}