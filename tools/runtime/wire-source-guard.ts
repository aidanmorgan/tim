import assert from 'node:assert/strict';
import { realpathSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import type { CallExpression, Expression, Identifier, Node, StringLiteralLike } from 'typescript';

const root = realpathSync(process.cwd());
const compiler = fileURLToPath(import.meta.resolve('typescript'));
assert.equal(compiler, path.join(root, 'node_modules/typescript/lib/typescript.js'));
assert.equal(realpathSync(compiler), compiler);
const { default: ts } = await import('typescript');

function unwrap(expression: Expression): Expression {
    let inner = expression;
    while (ts.isParenthesizedExpression(inner) || ts.isAsExpression(inner) ||
        ts.isTypeAssertionExpression(inner) || ts.isNonNullExpression(inner) ||
        ts.isSatisfiesExpression(inner) || ts.isExpressionWithTypeArguments(inner)) {
        inner = inner.expression;
    }
    return inner;
}

function isIntegerLiteral(expression: Expression): boolean {
    const literal = unwrap(expression);
    if (ts.isPrefixUnaryExpression(literal) &&
        (literal.operator === ts.SyntaxKind.PlusToken || literal.operator === ts.SyntaxKind.MinusToken)) {
        return isIntegerLiteral(literal.operand);
    }
    return ts.isNumericLiteral(literal) && Number.isInteger(Number(literal.text));
}

function literalName(expression: Expression): StringLiteralLike | undefined {
    const literal = unwrap(expression);
    return ts.isStringLiteralLike(literal) ? literal : undefined;
}

function staticName(expression: Expression): StringLiteralLike | Identifier | undefined {
    const target = unwrap(expression);
    if (ts.isElementAccessExpression(target)) return literalName(target.argumentExpression);
    const name = ts.isPropertyAccessExpression(target) ? target.name : target;
    return ts.isIdentifier(name) ? name : undefined;
}

function frameName(node: Node): StringLiteralLike | Identifier | undefined {
    if (ts.isIdentifier(node)) return node;
    if (ts.isElementAccessExpression(node)) return literalName(node.argumentExpression);
    if (ts.isComputedPropertyName(node)) return literalName(node.expression);
    if (!ts.isStringLiteralLike(node)) return undefined;

    // Computed and element keys are handled at their containing node.
    const parent = node.parent;
    if ((ts.isBindingElement(parent) && parent.propertyName === node) ||
        (ts.isPropertyAssignment(parent) && parent.name === node) ||
        ((ts.isImportSpecifier(parent) || ts.isExportSpecifier(parent)) && (parent.propertyName === node || parent.name === node))) {
        return node;
    }
    return undefined;
}

/** The argument of a builder call that says which slot of a table it writes, or how many slots the table has. */
function tableSlot(name: string, call: CallExpression): Expression | undefined {
    if (name === '__offset') return call.arguments[1];
    return name === 'startObject' || name.startsWith('addField') ? call.arguments[0] : undefined;
}

interface Violation { path: string; line: number; reason: string; }
function scan(file: string, text: string, frameAdapter: boolean): Violation[] {
    const source = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true);
    const violations: Violation[] = [];
    function report(node: Node, reason: string): void {
        const { line } = source.getLineAndCharacterOfPosition(node.getStart(source));
        violations.push({ path: file, line: line + 1, reason });
    }
    function visit(node: Node): void {
        if (!frameAdapter) {
            const reference = frameName(node);
            if (reference?.text === '__has_identifier' || reference?.text === 'SIZE_PREFIX_LENGTH') {
                report(reference, 'frame check outside the shared frame adapter');
            }
        }
        if (ts.isCallExpression(node)) {
            const target = staticName(node.expression);
            if (target) {
                const slot = tableSlot(target.text, node);
                if (slot && isIntegerLiteral(slot)) report(target, 'literal FlatBuffers table slot or size');
            }
        }
        ts.forEachChild(node, visit);
    }
    visit(source);
    return violations;
}

let text = '';
for await (const chunk of process.stdin) text += String(chunk);
const request: unknown = JSON.parse(text);
assert.ok(Array.isArray(request));
const results = request.flatMap((item: unknown) => {
    assert.ok(item && typeof item === 'object' && 'path' in item && 'text' in item && 'frameAdapter' in item);
    assert.ok(typeof item.path === 'string' && typeof item.text === 'string' && typeof item.frameAdapter === 'boolean');
    return scan(item.path, item.text, item.frameAdapter);
});
process.stdout.write(JSON.stringify(results));
