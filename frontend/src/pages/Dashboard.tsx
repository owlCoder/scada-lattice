import TopBar from "../components/layout/TopBar";
import { useTheme } from "../hooks/useTheme";
import { useState } from "react";
import Sidebar from "../components/layout/Sidebar";
import type { Page } from "../types/Page";
import AllProjectsPage from "./AllProjectsPage";
import OverviewPage from "./OverviewPage";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import type { ScadaProject } from "../models/projects/ScadaProject";
import EventsPage from "../events/EventsPage";
import { CommandPanel } from "../commands/CommandPanel";
import { demoProjectId } from "../commands/demo";
import { commandMode } from "../commands/environment";

const pages: Partial<Record<Page, React.ComponentType>> = {     // later extract to a separate file and import it here
    overview: OverviewPage,
    events: EventsPage,
};

export default function Dashboard() {
    const [page, setPage] = useState<Page>("projects");
    const [selectedProject, setSelectedProject] = useState<ScadaProject | null>(null);
    const [sidebarOpen, setSidebarOpen] = useState(false);
    const { theme, toggleTheme } = useTheme();
    const navigate = useNavigate();
    const [searchParams, setSearchParams] = useSearchParams();
    const requestedProject = searchParams.get("commandProject");
    const activePage = requestedProject ? "commands" : page;
    const commandProject = requestedProject ?? (commandMode === "backend-demo" ? demoProjectId
        : commandMode === "mock" ? selectedProject?.id ?? demoProjectId : undefined);

    const sideBar = activePage === "projects" || activePage === "profile";
    const CurrentPage = pages[activePage] || OverviewPage;

    const navigatePage = (nextPage: Page) => {
        if (nextPage === "login") {
            // clear user authentication state here (from local storage) localStorage.removeItem("authToken");
            navigate("/"); // redirect to login page
            return;
        }
        if (nextPage === "projects") {
            setSelectedProject(null);
            if (requestedProject) {
                navigate("/projects");
                return;
            }
        }
        if (requestedProject && nextPage !== "commands") {
            const nextParams = new URLSearchParams(searchParams);
            nextParams.delete("commandProject");
            setSearchParams(nextParams);
        }
        setPage(nextPage);
        setSidebarOpen(false);
    };
    return (
        <div className="app-shell">
            <TopBar
                theme={theme}
                project={selectedProject || undefined}
                onThemeToggle={toggleTheme}
                onMenuToggle={() => setSidebarOpen(!sidebarOpen)}
                onNavigate={navigatePage}
            />
            {!sideBar && <Sidebar page={activePage} onChange={navigatePage} open={sidebarOpen} />}
            <main className={sideBar ? "main-content main-content--standalone" : "main-content"}>
                {activePage === "projects" ? (
                    <>
                        {commandMode !== "http" && <Link className="button button--secondary command-demo-link"
                            to={"/dashboard?" + new URLSearchParams({ commandProject: demoProjectId })}>
                            Open command demo
                        </Link>}
                        <AllProjectsPage setSelectedProject={setSelectedProject} onOpenProject={() => setPage("overview")} />
                    </>
                ) : activePage === "commands" ? (
                    commandProject ? <CommandPanel key={commandProject} projectId={commandProject}
                        projectName={commandMode === "mock" && commandProject === selectedProject?.id
                            ? selectedProject.name : undefined} /> : (
                        <div className="page-heading">
                            <div><h1>Simulator commands</h1><p>Select a project to view its simulator instances.</p></div>
                            <Link className="button button--secondary" to="/projects">Open projects</Link>
                        </div>
                    )
                ) : (
                    <CurrentPage />
                )}
            </main>
        </div>
    );
}
