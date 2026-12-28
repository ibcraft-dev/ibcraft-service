"use client";

import style from "./questions.module.css";
import { useMinecraftVersion } from "@hooks/useMinecraftVersion";
import { getMinecraftFaq } from "@lib/minecraftFaq";

function QuestionsBlock() {
    const minecraftVersion = useMinecraftVersion();

    return (
        <div className={style.questions_block}>
            <div className="container">
                <h1 className={style.qa_title}>Часто задаваемые вопросы</h1>
                <div className={style.questions_grid}>
                    {getMinecraftFaq(minecraftVersion).map(({ question, answer }) => (
                        <details key={question} className={style.question}>
                            <summary>{question}</summary>
                            <div className={style.res_block}>
                                <p className={style.question_response}>{answer}</p>
                            </div>
                        </details>
                    ))}
                </div>
            </div>
        </div>
    );
}

export default QuestionsBlock;
