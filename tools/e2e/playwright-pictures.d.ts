/** The reader of PNG pictures that Playwright brings with it, without types. Only what the suites use is declared. */
declare module 'playwright-core/lib/utilsBundle' {
    interface Picture { readonly width: number; readonly height: number; readonly data: Buffer }
    export const PNG: { readonly sync: { readonly read: (file: Buffer) => Picture } };
}
