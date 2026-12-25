/** The six-digit code in one of our texts, or null. The last line is the app's hash, which can hold digits too, so the first match counts. */
export const codeIn = (text: string) => text.match(/(?<!\d)\d{6}(?!\d)/)?.[0] ?? null;
