import assert from 'node:assert/strict';
import { globSync, readFileSync } from 'node:fs';
import test from 'node:test';
import ts from 'typescript';

test('拒绝日志与指标声明中的载荷、凭据、动态字段以及高基数标识', () => {
  for (const snippet of [
    'console.log(request)', 'logger.error(error)', 'process.stderr.write(input)',
    'log.publish({ stage, outcome, durationMs, payload })',
    'log.publish({ stage, outcome: password, durationMs })',
    'log.publish({ ...credentials })', 'log.publish(body)',
    'duration.publish({ stage, outcome, seconds, userId })',
    'duration.publish({ stage, outcome, seconds, runId })',
    'duration.publish({ stage: runId, outcome, seconds })',
  ]) assert.throws(() => inspect(snippet), /不安全/, snippet);
});

test('Assistant、Tool、Model、Evaluation 与宿主的日志及指标仅使用白名单', () => {
  const files = globSync(['services/ai-api/src/**/*.ts', 'modules/{assistant,tool,model,evaluation}/core/src/**/*.ts']);
  const outputs = files.flatMap(file => inspect(readFileSync(file, 'utf8')));
  assert.deepEqual(outputs.sort(), ['duration.publish', 'log.publish']);
});

function inspect(text) {
  const source = ts.createSourceFile('source.ts', text, ts.ScriptTarget.Latest, true);
  const allowed = new Map([
    ['log.publish', ['stage', 'outcome', 'durationMs']],
    ['duration.publish', ['stage', 'outcome', 'seconds']],
  ]);
  const outputs = [];
  function visit(node) {
    if (ts.isCallExpression(node)) {
      const name = node.expression.getText(source);
      const reject = () => { throw Error('不安全的遥测出口 ' + name); };
      if (/\b(console|logger|process\.std(out|err))\b/i.test(name)) reject();
      if (name.endsWith('.publish') && name !== 'this.publish') {
        const fields = allowed.get(name);
        const [message] = node.arguments;
        if (!fields || node.arguments.length !== 1 || !ts.isObjectLiteralExpression(message) ||
            message.properties.length !== fields.length ||
            !message.properties.every(prop => ts.isShorthandPropertyAssignment(prop) &&
              !prop.objectAssignmentInitializer && fields.includes(prop.name.text))) reject();
        outputs.push(name);
      }
    }
    ts.forEachChild(node, visit);
  }
  visit(source);
  return outputs;
}
