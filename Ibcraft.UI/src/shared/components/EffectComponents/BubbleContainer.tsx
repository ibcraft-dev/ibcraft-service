import style from "./bubble.module.css";

export default function BubbleBackground() {
    return (
        <div className={style.sky} aria-hidden="true">
            {Array.from({ length: 10 }, (_, i) => (
                <span
                    key={i}
                    style={{
                        left: ((i * 37) % 100) + "%",
                        animationDelay: -i * 2.45 + "s",
                        animationDuration: 14 + i + "s",
                        width: 14 + i * 2 + "px",
                    }}
                />
            ))}
        </div>
    );
}
