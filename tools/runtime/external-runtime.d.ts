// Exact external boundaries used by the converted worker. The remaining clock glue
// keeps its separate conversion owner; these declarations do not emit a second runtime.
declare module '*dotnet.js' {
    interface RuntimeBuilder {
        withModuleConfig(config: { onDownloadResourceProgress(loaded: number, requested: number): void }): RuntimeBuilder;
        create(): Promise<import('./worker-contracts.js').ManagedRuntime>;
    }
    export const dotnet: RuntimeBuilder;
}
