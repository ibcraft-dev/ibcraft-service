export function isWinter(date: Date): boolean {
    const month = date.getMonth();
    return month === 11 || month === 0 || month === 1;
}

export function untilTomorrow(date: Date): number {
    const midnight = new Date(date);
    midnight.setHours(24, 0, 0, 0);
    return midnight.getTime() - date.getTime();
}
