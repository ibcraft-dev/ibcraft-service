"use client";

import { useEffect, useRef, type ReactNode } from "react";
import { X } from "lucide-react";
import style from "./Modal.module.css";

type ModalProps = {
    isOpen: boolean;
    onClose: () => void;
    label: string;
    canClose?: boolean;
    side?: "left" | "right";
    className?: string;
    children: ReactNode;
};

// Native modal dialogs keep focus and pointer input inside the top layer.
export default function Modal({
    isOpen,
    onClose,
    label,
    canClose = true,
    side,
    className = "",
    children,
}: ModalProps) {
    const ref = useRef<HTMLDialogElement>(null);
    useEffect(() => {
        const dialog = ref.current;
        if (!dialog || !isOpen) return;
        dialog.showModal();
        return () => dialog.close();
    }, [isOpen]);

    return isOpen ? (
        <dialog
            ref={ref}
            aria-label={label}
            data-side={side}
            className={style.dialog + " " + className}
            onCancel={(event) => {
                event.preventDefault();
                if (canClose) onClose();
            }}
            onClick={(event) => {
                if (event.target === event.currentTarget && canClose) onClose();
            }}
        >
            <div className={style.inner}>
                {canClose && (
                    <button className={style.close} aria-label="Закрыть" type="button" onClick={onClose}>
                        <X size={20} />
                    </button>
                )}
                {children}
            </div>
        </dialog>
    ) : null;
}
