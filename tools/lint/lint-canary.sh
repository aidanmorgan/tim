#!/bin/sh
# A lint rule that stops running must fail the checks, because oxlint says nothing of it. active-rules.ts requires that every rule which the
# settings name is in force, in every folder. Two kinds can be in force and still find nothing, so this plants faults for them: a rule from
# a plugin, which oxlint supports in alpha only, and a rule that needs types. It plants one function over both complexity limits and one at
# both, and requires exactly the two reports of the first. Then it plants one fault for each rule that needs types, and requires one report
# of that rule, in the file of its fault.
set -eu
node tools/lint/active-rules.ts

canary=$(mktemp -d "${TMPDIR:-/tmp}/lint-canary.XXXXXX")
trap 'rm -rf "$canary"' EXIT
mkdir "$canary/typed"

refuse() {
    echo "error: $1 The report was:" >&2
    printf '%s\n' "$report" >&2
    exit 1
}

# branches <name> <ifs> <loops>: cyclomatic complexity is 1 + ifs + loops; cognitive complexity is ifs + 1 + 2 + ... + loops.
branches() {
    echo "export function $1(x: number) {"
    echo "    let y = 0;"
    i=0; while [ $i -lt "$2" ]; do i=$((i + 1)); echo "    if (x === $i) y += $i;"; done
    i=0; while [ $i -lt "$3" ]; do i=$((i + 1)); echo "    while (y < x + $i) {"; done
    echo "    y++;"
    i=0; while [ $i -lt "$3" ]; do i=$((i + 1)); echo "    }"; done
    echo "    return y;"
    echo "}"
}
{ branches over 16 4; branches within 15 4; } > "$canary/canary.ts"

report=$(oxlint -c .oxlintrc.json -f unix "$canary/canary.ts" 2>&1) || true
for rule in complexity cognitive-complexity; do
    [ "$(printf '%s\n' "$report" | grep -cF "($rule)")" -eq 1 ] || refuse "$rule must report the planted function over the limit, and only that one."
done

# fault <rule>: standard input is a file with one fault against the rule. Another rule may report it too.
planted=
fault() {
    planted="$planted $1"
    { cat; echo 'export {};'; } > "$canary/typed/$1.ts"
}
fault await-thenable << 'END'
declare const maybe: string | undefined;
export async function awaited() { await maybe; }
END
fault consistent-type-exports << 'END'
interface Shape { side: number }
export { Shape };
END
fault no-array-delete << 'END'
declare const list: number[];
delete list[0];
END
fault no-base-to-string << 'END'
export const words = String({ side: 1 });
END
fault no-confusing-void-expression << 'END'
declare function run(): void;
export const result = run();
END
fault no-deprecated << 'END'
/** @deprecated Use another. */
declare function old(): void;
old();
END
fault no-duplicate-type-constituents << 'END'
export type Twice = string | string;
END
fault no-floating-promises << 'END'
declare function late(): Promise<void>;
late();
END
fault no-for-in-array << 'END'
declare const list: number[];
for (const index in list) console.log(index);
END
fault no-implied-eval << 'END'
setTimeout('run()', 1);
END
fault no-meaningless-void-operator << 'END'
declare function run(): void;
void run();
END
fault no-misused-promises << 'END'
declare function late(): Promise<void>;
[1].forEach(async () => { await late(); });
END
fault no-misused-spread << 'END'
declare const waiting: Promise<number>;
export const copy = { ...waiting };
END
fault no-mixed-enums << 'END'
export enum Mixed { Number = 1, Text = 'text' }
END
fault no-non-null-assertion << 'END'
declare const maybe: string | undefined;
export const sure = maybe!;
END
fault no-redundant-type-constituents << 'END'
export type Anything = string | unknown;
END
fault no-unnecessary-boolean-literal-compare << 'END'
declare const open: boolean;
export const isOpen = open === true;
END
fault no-unnecessary-condition << 'END'
declare const shape: { side: number };
export const side = shape?.side;
END
fault no-unnecessary-qualifier << 'END'
export enum Sides { One = 1, Two = Sides.One }
END
fault no-unnecessary-template-expression << 'END'
declare const word: string;
export const same = `${word}`;
END
fault no-unnecessary-type-arguments << 'END'
declare function make<T = number>(): T[];
export const made = make<number>();
END
fault no-unnecessary-type-assertion << 'END'
declare const word: string;
export const same = word as string;
END
fault no-unnecessary-type-conversion << 'END'
declare const word: string;
export const same = String(word);
END
fault no-unnecessary-type-parameters << 'END'
export declare function show<T>(value: T): void;
END
fault no-unsafe-argument << 'END'
declare const loose: any;
declare function takes(text: string): void;
takes(loose);
END
fault no-unsafe-assignment << 'END'
declare const loose: any;
export const assigned: string = loose;
END
fault no-unsafe-call << 'END'
declare const loose: any;
loose();
END
fault no-unsafe-class-instance-assignment << 'END'
class Metre { value = 1; }
class Second { value = 1; }
export const length: Metre = new Second();
END
fault no-unsafe-enum-assignment << 'END'
enum Kind { One, Two }
export const converted: Kind = 1;
END
fault no-unsafe-enum-comparison << 'END'
enum Kind { One, Two }
enum Other { One }
declare const kind: Kind;
export const compared = kind === Other.One;
END
fault no-unsafe-member-access << 'END'
declare const loose: any;
export const member = String(loose.name);
END
fault no-unsafe-return << 'END'
declare const loose: any;
export function returned(): string { return loose; }
END
fault no-unsafe-type-assertion << 'END'
declare const loose: unknown;
export const asserted = loose as string;
END
fault no-unsafe-unary-minus << 'END'
declare const word: string;
export const negative = -word;
END
fault no-useless-default-assignment << 'END'
export const sum = [1].map((value = 0) => value + 1);
END
fault non-nullable-type-assertion-style << 'END'
declare const maybe: string | undefined;
export const sure = maybe as string;
END
fault only-throw-error << 'END'
export function fail() { throw 'words'; }
END
fault prefer-find << 'END'
declare const list: number[];
export const first = list.filter(value => value > 1)[0];
END
fault prefer-includes << 'END'
declare const list: number[];
export const has = list.indexOf(1) !== -1;
END
fault prefer-nullish-coalescing << 'END'
declare const maybe: string | undefined;
export const word = maybe || 'none';
END
fault prefer-optional-chain << 'END'
declare const maybe: { inner?: { side: number } } | undefined;
export const side = maybe && maybe.inner;
END
fault prefer-promise-reject-errors << 'END'
export const refused = Promise.reject('words');
END
fault prefer-readonly << 'END'
export class Shape { private side = 1; area() { return this.side; } }
END
fault prefer-reduce-type-parameter << 'END'
export const all = [1].reduce((list, value) => [...list, value], [] as number[]);
END
fault prefer-regexp-exec << 'END'
declare const word: string;
export const found = word.match(/a/);
END
fault prefer-return-this-type << 'END'
export class Chain { next(): Chain { return this; } }
END
fault prefer-string-starts-ends-with << 'END'
declare const word: string;
export const starts = word[0] === 'a';
END
fault related-getter-setter-pairs << 'END'
export interface Box { get side(): string; set side(value: number); }
END
fault require-array-sort-compare << 'END'
declare const list: number[];
list.sort();
END
fault require-await << 'END'
export async function early() { return 1; }
END
fault restrict-plus-operands << 'END'
declare const word: string;
export const sum = word + 1n + { side: 1 };
END
fault restrict-template-expressions << 'END'
declare const shape: { side: number };
export const words = `the ${shape}`;
END
fault return-await << 'END'
declare function late(): Promise<number>;
export async function caught() { try { return late(); } catch { return 0; } }
END
fault strict-void-return << 'END'
declare function each(callback: () => void): void;
each(() => 1);
END
fault switch-exhaustiveness-check << 'END'
enum Kind { One, Two }
declare const kind: Kind;
export function chosen() { switch (kind) { case Kind.One: return 1; } return 0; }
END
fault unbound-method << 'END'
declare class Shape { area(): number; }
declare const shape: Shape;
export const loosened = shape.area;
END
fault use-unknown-in-catch-callback-variable << 'END'
declare function late(): Promise<void>;
export const ended = late().catch(error => { console.log('failed', error); });
END
echo '{ "compilerOptions": { "strict": true, "target": "es2022", "module": "es2022", "lib": ["es2022", "dom"], "types": [] }, "include": ["*.ts"] }' > "$canary/typed/tsconfig.json"

report=$(oxlint --type-aware -c .oxlintrc.typed.json -f unix "$canary/typed" 2>&1) || true
for rule in $planted; do
    [ "$(printf '%s\n' "$report" | grep -F "/$rule.ts:" | grep -cF "($rule)")" -eq 1 ] || refuse "$rule must report its planted fault once."
done
# A rule that is added without its fault would be able to stop unseen.
for rule in $(grep -o '"typescript/[a-z-]*"' .oxlintrc.typed.json | tr -d '"' | cut -d/ -f2); do
    case "$planted " in *" $rule "*) ;; *) refuse "$rule is in .oxlintrc.typed.json and has no planted fault in tools/lint/lint-canary.sh." ;; esac
done
