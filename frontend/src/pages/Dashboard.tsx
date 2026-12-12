import TopBar from "../components/layout/TopBar";
import { useTheme } from "../hooks/useTheme";
import { useState } from "react";
import Sidebar from "../components/layout/Sidebar";
import type { Page } from "../types/Page";
import AllProjectsPage from "./AllProjectsPage";
import OverviewPage from "./OverviewPage";
import { useNavigate } from "react-router-dom";
import type { ScadaProject } from "../models/projects/ScadaProject";
import TrendsPage from "../trends/TrendsPage";

const pages: Partial<Record<Page, React.ComponentType<{ projectId?: string }>>> = {     // later extract to a separate file and import it here
    overview: OverviewPage,
    trends: TrendsPage,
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
            // clear user authentication state here (from local storage) localStorage.removeItem("authToken");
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
                ) : (
                    <CurrentPage key={selectedProject?.id} projectId={selectedProject?.id} />
                )}
            </main>
        </div>
    );
}