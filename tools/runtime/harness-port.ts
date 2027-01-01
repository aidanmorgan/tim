export class HarnessPort {
    readonly messages: unknown[] = [];
    onmessage: ((event: MessageEvent<unknown>) => void) | null = null;
    postMessage(message: unknown): void { this.messages.push(message); }
    start(): void {}
    close(): void { this.onmessage = null; }
}
