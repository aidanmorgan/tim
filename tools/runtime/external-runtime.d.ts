// Exact external boundaries used by the converted worker; these declarations do not emit a second runtime.
// A declaration of this kind may not import by a relative name, so tsconfig.runtime.json gives worker-contracts.ts a name of its own.
declare module '*dotnet.js' {
    import type { ManagedRuntime } from 'worker-contracts';

    interface RuntimeBuilder {
        withModuleConfig: (config: { onDownloadResourceProgress: (loaded: number, requested: number) => void }) => RuntimeBuilder;
        create: () => Promise<ManagedRuntime>;
    }
    export const dotnet: RuntimeBuilder;
}
