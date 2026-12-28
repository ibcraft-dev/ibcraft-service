import Link from "next/link";
import style from './button.module.css';
import Image from 'next/image'

interface OptionButtonProps {
    children: React.ReactNode;
    onClick: () => void;
    disabled: boolean;
    loading: boolean;
    className?: string;
    icon: string;
    href?: string;
}


export default function OptionsButton({children, onClick, disabled, loading, className, icon, href}: OptionButtonProps) {
    const classNames = `${style.buttonOption} ${className ? className : style.padding} ${disabled ? "disabled_btn" : ""} ${loading ? "loading" : ""}`;
    const content = (
        <>
            {icon && (
                <Image src={icon} width={20} height={20} alt="" style={{position: "relative", marginTop: "3px"}}/>
            )}
            {children}
        </>
    );

    if (href) {
        return (
            <Link className={classNames} onClick={onClick} href={href}>
                {content}
            </Link>
        );
    }

    return (
        <button className={classNames} onClick={onClick} disabled={disabled || loading} type="button">
            {content}
        </button>
    );
}
