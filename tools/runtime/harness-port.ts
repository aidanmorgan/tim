export class HarnessPort {
    readonly messages: unknown[] = [];
    onmessage: ((event: MessageEvent<unknown>) => void) | null = null;
    postMessage(message: unknown) { this.messages.push(message); }
    start() {}
    close() { this.onmessage = null; }
}
