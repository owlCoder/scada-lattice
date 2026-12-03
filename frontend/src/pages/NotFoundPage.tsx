import { Link } from "react-router-dom";
import Icon from "../components/ui/Icon";

export default function NotFoundPage() {
  return (
    <main className="not-found-page" aria-labelledby="not-found-title">
      <section className="not-found-card">
        <div className="not-found-brand">
          <span className="brand-mark" aria-hidden="true">
            <span />
            <span />
            <span />
          </span>
          <strong>
            SCADA<span>Lattice</span>
          </strong>
        </div>

        <p className="not-found-status">
          <span />
          Route unavailable
        </p>
        <p className="not-found-code" aria-hidden="true">
          404
        </p>
        <h1 id="not-found-title">Page not found</h1>
        <p className="not-found-copy">
          The page you’re looking for isn’t available in this workspace.
        </p>

        <Link to="/" className="button button--primary not-found-action">
          <Icon name="user" size={16} />
          Return to sign in
        </Link>

        <p className="not-found-reference">
          <span>HTTP STATUS</span>
          <strong>404</strong>
          <span>RESOURCE NOT FOUND</span>
        </p>
      </section>
    </main>
  );
}
