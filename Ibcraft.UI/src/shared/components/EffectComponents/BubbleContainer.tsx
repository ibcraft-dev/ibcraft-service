"use client";

import { useEffect } from "react";

function BubbleBackground() {
    useEffect(() => {
        const bubbleContainer = document.getElementById("bubble-container");
        if (!bubbleContainer) return;

        const bubbles: SVGSVGElement[] = [];

        for (let i = 0; i < 20; i++) {
            const bubble = document.createElement("svg");
            bubble.className = "bubble";
            bubble.style.width = `${Math.random() * 40 + 10}px`;
            bubble.style.height = bubble.style.width;
            bubble.style.left = `${Math.random() * 100}vw`;
            bubble.style.bottom = `${Math.random() * 100}vh`;
            bubble.style.animationDuration = `${Math.random() * 3 + 4}s`;
            bubbleContainer.appendChild(bubble);
            bubbles.push(bubble);
        }

        return () => bubbles.forEach((bubble) => bubble.remove());
    }, []);

    return <div id="bubble-container" className="bubble_background" aria-hidden="true" />;
}

export default BubbleBackground;
