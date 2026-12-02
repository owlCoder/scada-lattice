import Icon from "./Icon";

interface StatCardProps {
  label: string;
  value: string;
  detail: string;
  icon: string;
  tone?: string;
}

export default function StatCard({ label, value, detail, icon, tone = "cyan" }: StatCardProps) {
  return (
    <article className="stat-card">
      <div className={`stat-icon stat-icon--${tone}`}>
        <Icon name={icon} size={20} />
      </div>
      <div>
        <p className="eyebrow">{label}</p>
        <strong className="stat-value">{value}</strong>
        <p className="stat-detail">{detail}</p>
      </div>
    </article>
  );
}
