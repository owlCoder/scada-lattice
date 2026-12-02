import { useState } from "react";
import Icon from "../components/ui/Icon";
import { useNavigate } from "react-router-dom";
import { Images } from "../constants/images";

export default function LoginPage() {
    const navigate = useNavigate();
    const [email, setEmail] = useState<string>("pera@gmail.com");
    const [password, setPassword] = useState<string>("pera123");
    const [showPassword, setShowPassword] = useState<boolean>(false);
    const [error, setError] = useState<string>("");

    const submit = (event: React.FormEvent) => {
        event.preventDefault();
        if (!email || !password) {
            setError("Enter your email and password to continue.");
            return;
        }
        // login logic here, after that navigate to the dashboard
        navigate("/dashboard");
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
                        <span>Email address</span>
                        <input
                            value={email}
                            onChange={(event) => setEmail(event.target.value)}
                            type="email"
                            placeholder="you@company.com"
                        />
                    </label>
                    <label className="field">
                        <span>Password</span>
                        <div className="password-field">
                            <input
                                value={password}
                                onChange={(event) => setPassword(event.target.value)}
                                type={showPassword ? "text" : "password"}
                            />
                            <button type="button" onClick={() => setShowPassword(!showPassword)}>
                                <Icon name="eye" size={16} />
                            </button>
                        </div>
                    </label>

                    {error && (
                        <div className="inline-error">
                            <Icon name="warning" size={15} />
                            {error}
                        </div>
                    )}
                    <button className="button button--primary login-submit" type="submit">
                        Log in <svg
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