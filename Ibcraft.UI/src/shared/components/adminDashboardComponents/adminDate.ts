const localDate = new Intl.DateTimeFormat("ru-RU", {
    dateStyle: "short",
    timeStyle: "short",
});

export function adminDate(value: string | null) {
    if (!value || value.startsWith("0001-01-01")) return "Неизвестно";
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? "Неизвестно" : localDate.format(date);
}
