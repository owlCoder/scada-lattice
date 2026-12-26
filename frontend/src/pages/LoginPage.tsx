import { useState } from "react";
import Icon from "../components/ui/Icon";
import { useNavigate } from "react-router-dom";
import { Images } from "../constants/images";
import { login, LoginError } from "../auth/api";

export default function LoginPage() {
    const navigate = useNavigate();
    const [userId, setUserId] = useState<string>("");
    const [password, setPassword] = useState<string>("");
    const [showPassword, setShowPassword] = useState<boolean>(false);
    const [error, setError] = useState<string>("");
    const [busy, setBusy] = useState<boolean>(false);

    const submit = async (event: React.FormEvent) => {
        event.preventDefault();
        if (!userId.trim() || !password) {
            setError("Enter your user ID and password to continue.");
            return;
        }
        setBusy(true);
        setError("");
        try {
            await login(userId.trim(), password);
            navigate("/dashboard");
        } catch (failure) {
            const message = failure instanceof LoginError ? failure.message : "Sign-in failed. Please try again.";
            const reference = failure instanceof LoginError && failure.correlationId ? ` Reference: ${failure.correlationId}` : "";
            setError(message + reference);
            setPassword("");
        } finally {
            setBusy(false);
        }
    };

    return (
        <main className="login-page">
            <section className="login-form-side">
                <div className="login-brand">
                    <div className="brand-mark">
                        <span />
                        <span />
                        <span />
                    </div>
                    <strong>
                        SCADA<span>Lattice</span>
                    </strong>
                </div>
                <form className="login-form" onSubmit={submit}>
                    <p className="overline">Welcome back</p>
                    <h1>
                        Your processes.
                        <br />
                        Under control.
                    </h1>
                    <p>Sign in to your industrial workspace.</p>
                    <label className="field">
                        <span>User ID</span>
                        <input
                            id="login-user-id"
                            value={userId}
                            onChange={(event) => setUserId(event.target.value)}
                            type="text"
                            autoComplete="username"
                            placeholder="e.g. sc12-operator"
                        />
                    </label>
                    <label className="field">
                        <span>Password</span>
                        <div className="password-field">
                            <input
                                id="login-password"
                                value={password}
                                onChange={(event) => setPassword(event.target.value)}
                                type={showPassword ? "text" : "password"}
                                autoComplete="current-password"
                            />
                            <button type="button" aria-label={showPassword ? "Hide password" : "Show password"} onClick={() => setShowPassword(!showPassword)}>
                                <Icon name="eye" size={16} />
                            </button>
                        </div>
                    </label>

                    {error && (
                        <div className="inline-error" role="alert">
                            <Icon name="warning" size={15} />
                            {error}
                        </div>
                    )}
                    <button className="button button--primary login-submit" type="submit" disabled={busy}>
                        {busy ? "Signing in…" : "Log in"} <svg
                            xmlns="http://www.w3.org/2000/svg"
                            width="20"
                            height="20"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            strokeWidth="2"
                            strokeLinecap="round"
                            strokeLinejoin="round"
                            className="h-3 w-3"
                        >
                            <path d="M5 12h14" />
                            <path d="m12 5 7 7-7 7" />
                        </svg>
                    </button>
                    <small>Protected access. Every action is auditable.</small>
                </form>

            </section>
            <section className="login-visual">
                <div className="login-copy">
                    <p className="overline">Simulate / Monitor / Control</p>
                    <h2>
                        Clarity at every
                        <br />
                        point of the process.
                    </h2>
                    <p>
                        A modular SCADA workspace built for confident decisions. From the first signal to the
                        final command.
                    </p>
                </div>
                <section >
                    <img
                        src={Images.loginImage}
                        alt="SCADALattice industrial monitoring workspace preview"
                    />
                </section>
                <div className="login-features">
                    <div>
                        <Icon name="eye" />
                        <strong>Real-time visibility</strong>
                        <small>Live signals and alarms</small>
                    </div>
                    <div>
                        <Icon name="shield" />
                        <strong>Secure by design</strong>
                        <small>Role-based access</small>
                    </div>
                    <div>
                        <Icon name="layers" />
                        <strong>Built to extend</strong>
                        <small>Open API, any process</small>
                    </div>
                </div>
            </section>
        </main>
    );
}