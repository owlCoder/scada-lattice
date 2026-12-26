import TopBar from "../components/layout/TopBar";
import { useTheme } from "../hooks/useTheme";
import { useState } from "react";
import Sidebar from "../components/layout/Sidebar";
import type { Page } from "../types/Page";
import AllProjectsPage from "./AllProjectsPage";
import OverviewPage from "./OverviewPage";
import { useNavigate } from "react-router-dom";
import type { ScadaProject } from "../models/projects/ScadaProject";
import EventsPage from "../events/EventsPage";
import ProcessesPage from "../processes/ProcessesPage";
import { clearSession } from "../auth/session";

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

    const sideBar = page === "projects" || page === "profile";
    const CurrentPage = pages[page] || OverviewPage;

    const navigatePage = (nextPage: Page) => {
        if (nextPage === "login") {
            clearSession();
            navigate("/"); // redirect to login page
            return;
        }
        if (nextPage === "projects") {
            setSelectedProject(null);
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
            {!sideBar && <Sidebar page={page} onChange={navigatePage} open={sidebarOpen} />}
            <main className={sideBar ? "main-content main-content--standalone" : "main-content"}>
                {page === "projects" ? (
                    <AllProjectsPage setSelectedProject={setSelectedProject} onOpenProject={() => setPage("overview")} />
                ) : page === "processes" ? (
                    <ProcessesPage projectName={selectedProject?.name} />
                ) : (
                    <CurrentPage />
                )}
            </main>
        </div>
    );
}