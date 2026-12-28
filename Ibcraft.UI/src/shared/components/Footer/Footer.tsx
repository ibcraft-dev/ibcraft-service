import style from "./footer.module.css"

function Footer() {
    return (
        <footer className={style.footer}>
            <div className="container">
                <div className={style.content}>
                    <p className={style.copyright}>Copyright © IB-Craft 2024. Все права защищены. Сервера IB-Craft не относятся к Mojang Studios.</p>
                </div>
            </div>
        </footer>
    )
}

export default Footer;
