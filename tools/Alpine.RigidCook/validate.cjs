// Pass the unpacked Khronos npm package directory and the GLB to validate.
const fs = require('node:fs');
const path = require('node:path');
const validator = require(path.resolve(process.argv[2]));
if (validator.version() !== '2.0.0-dev.3.10') {
  throw new Error('Expected Khronos glTF Validator 2.0.0-dev.3.10');
}
const file = process.argv[3];
validator.validateBytes(new Uint8Array(fs.readFileSync(file)), { uri: path.basename(file) })
  .then(report => {
    console.log(JSON.stringify(report, null, 2));
    process.exitCode = Number(report.issues.numErrors > 0 || report.issues.numWarnings > 0);
  }).catch(error => { console.error(error); process.exitCode = 1; });
