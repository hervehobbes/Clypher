-- Règles et scripts livrés par défaut. Les noms sont des données, en anglais, et ne se traduisent pas.
-- Source des tests : Clypher.Tests/Fixtures.

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('d966ec4b-6009-408f-b7c6-d7c5febfd8ff', 'Remove blank lines and spaces', '^\s*$\n?|\s+$|^\s+', '', 1, 1, 1, 0, 1, 'ALaDemande', 0, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('2bba610e-73a1-438f-9534-cda29650c3bf', 'Remove line breaks', '\r?\n', '', 1, 0, 0, 0, 1, 'ALaDemande', 1, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('07058ff8-56bf-49fd-814e-fce6a8e9992f', 'Collapse multiple spaces', '[ \t]{2,}', ' ', 1, 0, 0, 0, 1, 'ALaDemande', 2, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('91d36861-ed9f-48d4-b19d-696b95a11efa', 'Trim each line', '^[ \t]+|[ \t]+$', '', 1, 0, 1, 0, 1, 'ALaDemande', 3, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('03fe6024-4c18-4b70-a54c-3f8598bc5100', 'Remove tabs', '\t', '', 1, 0, 0, 0, 1, 'ALaDemande', 4, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('b3890a4c-1d80-4b99-83ab-c20eaa86caaf', 'Remove surrounding quotes', '^["''](.*)["'']$', '$1', 1, 0, 0, 1, 1, 'ALaDemande', 5, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('838ad36e-dc27-430b-8231-ca2ecba69151', 'Curly quotes to straight quotes', '[“”«»]', '"', 1, 0, 0, 0, 1, 'ALaDemande', 6, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('854fbbd4-de7e-46c9-8bc3-a10fb73c87dc', 'Curly apostrophes to straight apostrophes', '[’‘]', '''', 1, 0, 0, 0, 1, 'ALaDemande', 7, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('6e0db008-5d9a-4807-ac6d-04b8334b7b9f', 'Backslash to slash (Windows path to URL)', '\\', '/', 1, 0, 0, 0, 1, 'ALaDemande', 8, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('d403fd8c-3c83-421f-97bc-27e4433ad784', 'Double backslashes (path for C#)', '\\', '\\\\', 1, 0, 0, 0, 1, 'ALaDemande', 9, NULL);

INSERT INTO transform_rule
    (id, name, pattern, replacement, is_regex, ignore_case, multiline, singleline, is_enabled, execution_mode, order_index, last_used_at)
VALUES ('a6b0ab39-beed-4233-a0f6-57f3ff9725aa', 'Remove leading line numbers', '^[ \t]*\d+[:.\t ][ \t]?', '', 1, 0, 1, 0, 1, 'ALaDemande', 10, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('765bab12-6bdd-471b-b7be-69c442d0a572', 'camelCase', 'return input.trim().toLowerCase()
  .replace(/[\s_-]+(\w)/g, (m, c) => c.toUpperCase());', 'ALaDemande', 1, 0, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('39b4b6bf-c74c-4018-a0b0-f7864adb7009', 'UPPERCASE', 'return input.toUpperCase();', 'ALaDemande', 1, 1, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('1367bada-d52f-43c4-ac17-13ba901f62a5', 'lowercase', 'return input.toLowerCase();', 'ALaDemande', 1, 2, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('c273e163-191d-4988-bd4a-05ddabc7db09', 'Title Case', 'return input.replace(/\S+/g, function (w) {
  return w.charAt(0).toUpperCase() + w.slice(1).toLowerCase();
});', 'ALaDemande', 1, 3, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('57095985-3e30-4207-b86e-57da7d15ca5b', 'Sentence case', 'var s = input.toLowerCase();
return s.replace(/(^\s*|[.!?:]\s+|\n\s*)([a-z\u00e0-\u00ff])/g, function (m, p, c) {
  return p + c.toUpperCase();
});', 'ALaDemande', 1, 4, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('fa681358-ee09-4086-a654-f1396b3d4015', 'Invert case', 'var o = '''';
for (var i = 0; i < input.length; i++) {
  var c = input.charAt(i);
  var u = c.toUpperCase();
  o += (c === u) ? c.toLowerCase() : u;
}
return o;', 'ALaDemande', 1, 5, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('abe71d03-d336-428b-b4bb-341213964fec', 'ASCII only', 'var A = ''àáâãäåÀÁÂÃÄÅèéêëÈÉÊËìíîïÌÍÎÏòóôõöÒÓÔÕÖùúûüÙÚÛÜçÇñÑÿŸýÝ'';
var B = ''aaaaaaAAAAAAeeeeEEEEiiiiIIIIoooooOOOOOuuuuUUUUcCnNyYyY'';
var s = input;
var pairs = [[''\u0153'', ''oe''], [''\u0152'', ''OE''], [''\u00e6'', ''ae''], [''\u00c6'', ''AE''],
             [''\u00df'', ''ss''], [''\u2019'', "''"], [''\u2018'', "''"],
             [''\u201c'', ''"''], [''\u201d'', ''"''], [''\u00ab'', ''"''], [''\u00bb'', ''"''],
             [''\u2013'', ''-''], [''\u2014'', ''-''], [''\u2026'', ''...''], [''\u00a0'', '' '']];
for (var p = 0; p < pairs.length; p++) {
  s = s.split(pairs[p][0]).join(pairs[p][1]);
}
var o = '''';
for (var i = 0; i < s.length; i++) {
  var c = s.charAt(i);
  var k = A.indexOf(c);
  if (k >= 0) { o += B.charAt(k); }
  else if (s.charCodeAt(i) < 128) { o += c; }
}
return o;', 'ALaDemande', 1, 6, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('cc2ff84b-c86c-4bdf-a116-f6afb06bbdf4', 'Append one newline', 'return input + ''\n'';', 'ALaDemande', 1, 7, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('80fe3790-a9d0-4345-82ab-999496c67dde', 'Append two newlines', 'return input + ''\n\n'';', 'ALaDemande', 1, 8, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('81338851-489b-43bb-adf9-c87877b2d675', 'Append timestamp', 'function p(n) { return (n < 10 ? ''0'' : '''') + n; }
var d = new Date();
var stamp = d.getFullYear() + ''-'' + p(d.getMonth() + 1) + ''-'' + p(d.getDate()) +
            '' '' + p(d.getHours()) + '':'' + p(d.getMinutes()) + '':'' + p(d.getSeconds());
return input + '' '' + stamp;', 'ALaDemande', 1, 9, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('429b2d6f-1817-4918-894d-e8a7603d193e', 'Typoglycemia', 'return input.replace(/[A-Za-z\u00c0-\u00ff]{4,}/g, function (w) {
  var m = w.slice(1, -1).split('''');
  for (var i = m.length - 1; i > 0; i--) {
    var j = Math.floor(Math.random() * (i + 1));
    var t = m[i]; m[i] = m[j]; m[j] = t;
  }
  return w.charAt(0) + m.join('''') + w.charAt(w.length - 1);
});', 'ALaDemande', 1, 10, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('fff2a459-6ac7-4aca-9420-e113a499c5b4', 'PascalCase', 'var c = input.trim().toLowerCase().replace(/[\s_-]+(\w)/g, function (m, x) { return x.toUpperCase(); });
return c.charAt(0).toUpperCase() + c.slice(1);', 'ALaDemande', 1, 11, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('5ce101dd-0592-4024-b8e2-d9f3a99af077', 'snake_case', 'return input.trim()
  .replace(/([a-z0-9])([A-Z])/g, ''$1_$2'')
  .replace(/[\s\-.]+/g, ''_'')
  .replace(/_{2,}/g, ''_'')
  .toLowerCase();', 'ALaDemande', 1, 12, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('975e6502-f301-43e4-b973-0d30ed0fe1fe', 'kebab-case / slug', 'var A = ''àáâãäåèéêëìíîïòóôõöùúûüçñ'';
var B = ''aaaaaaeeeeiiiiooooouuuucn'';
var s = input.trim().toLowerCase(), o = '''';
for (var i = 0; i < s.length; i++) {
  var c = s.charAt(i), k = A.indexOf(c);
  o += (k >= 0) ? B.charAt(k) : c;
}
return o.replace(/[^a-z0-9]+/g, ''-'').replace(/^-+|-+$/g, '''');', 'ALaDemande', 1, 13, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('3e454ee8-91f3-4671-9db0-c108e55dad11', 'JSON pretty-print (2 spaces)', 'return JSON.stringify(JSON.parse(input), null, 2);', 'ALaDemande', 1, 14, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('fe5e0d4b-0f98-4bf7-b86d-f85c0fc60785', 'JSON minify', 'return JSON.stringify(JSON.parse(input));', 'ALaDemande', 1, 15, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('1f9b6ada-2e81-4399-bc58-8dc8f424b072', 'URL encode', 'return encodeURIComponent(input);', 'ALaDemande', 1, 16, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('0d56ae48-5101-4066-bf12-2e5cb1458879', 'URL decode', 'return decodeURIComponent(input.replace(/\+/g, '' ''));', 'ALaDemande', 1, 17, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('18797dd0-703e-4abf-887d-468e703c7bcb', 'Base64 encode', 'var K = ''ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'';
var b = [];
for (var i = 0; i < input.length; i++) {
  var c = input.charCodeAt(i);
  if (c < 0x80) { b.push(c); }
  else if (c < 0x800) { b.push(0xC0 | (c >> 6), 0x80 | (c & 63)); }
  else if (c >= 0xD800 && c <= 0xDBFF) {
    var c2 = input.charCodeAt(++i);
    var cp = ((c - 0xD800) << 10) + (c2 - 0xDC00) + 0x10000;
    b.push(0xF0 | (cp >> 18), 0x80 | ((cp >> 12) & 63), 0x80 | ((cp >> 6) & 63), 0x80 | (cp & 63));
  } else { b.push(0xE0 | (c >> 12), 0x80 | ((c >> 6) & 63), 0x80 | (c & 63)); }
}
var o = '''';
for (var i = 0; i < b.length; i += 3) {
  var n = (b[i] << 16) | ((b[i + 1] || 0) << 8) | (b[i + 2] || 0);
  o += K.charAt((n >> 18) & 63) + K.charAt((n >> 12) & 63) +
       (i + 1 < b.length ? K.charAt((n >> 6) & 63) : ''='') +
       (i + 2 < b.length ? K.charAt(n & 63) : ''='');
}
return o;', 'ALaDemande', 1, 18, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('f9981c2b-c4fb-46ff-9127-aa618c9abd03', 'Base64 decode', 'var K = ''ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'';
var s = input.replace(/[^A-Za-z0-9+/=]/g, ''''), b = [];
for (var i = 0; i < s.length; i += 4) {
  var n = (K.indexOf(s.charAt(i)) << 18) | (K.indexOf(s.charAt(i + 1)) << 12) |
          ((K.indexOf(s.charAt(i + 2)) & 63) << 6) | (K.indexOf(s.charAt(i + 3)) & 63);
  b.push((n >> 16) & 255);
  if (s.charAt(i + 2) !== ''='') { b.push((n >> 8) & 255); }
  if (s.charAt(i + 3) !== ''='') { b.push(n & 255); }
}
var o = '''', j = 0;
while (j < b.length) {
  var c = b[j++];
  if (c < 0x80) { o += String.fromCharCode(c); }
  else if (c < 0xE0) { o += String.fromCharCode(((c & 31) << 6) | (b[j++] & 63)); }
  else if (c < 0xF0) { o += String.fromCharCode(((c & 15) << 12) | ((b[j++] & 63) << 6) | (b[j++] & 63)); }
  else {
    var cp = (((c & 7) << 18) | ((b[j++] & 63) << 12) | ((b[j++] & 63) << 6) | (b[j++] & 63)) - 0x10000;
    o += String.fromCharCode(0xD800 + (cp >> 10), 0xDC00 + (cp & 1023));
  }
}
return o;', 'ALaDemande', 1, 19, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('1410a4a6-165e-490a-8602-bfd640b81af2', 'HTML escape', 'return input.replace(/&/g, ''&amp;'').replace(/</g, ''&lt;'').replace(/>/g, ''&gt;'')
            .replace(/"/g, ''&quot;'').replace(/''/g, ''&#39;'');', 'ALaDemande', 1, 20, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('c536ceea-a282-4d81-af0d-a3a6f2187fa9', 'Escape as C# string', 'var s = input.replace(/\\/g, ''\\\\'').replace(/"/g, ''\\"'')
             .replace(/\r/g, ''\\r'').replace(/\n/g, ''\\n'').replace(/\t/g, ''\\t'');
return ''"'' + s + ''"'';', 'ALaDemande', 1, 21, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('9442002e-b7ec-4652-b146-6ed358d70e8a', 'Sort lines (A-Z)', 'return input.split(/\r?\n/).sort(function (a, b) {
  return a.toLowerCase() < b.toLowerCase() ? -1 : (a.toLowerCase() > b.toLowerCase() ? 1 : 0);
}).join(''\n'');', 'ALaDemande', 1, 22, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('600d8bae-4dc3-4420-8369-8259f33f0843', 'Deduplicate lines', 'var seen = {}, out = [], lines = input.split(/\r?\n/);
for (var i = 0; i < lines.length; i++) {
  var k = lines[i];
  if (!Object.prototype.hasOwnProperty.call(seen, k)) { seen[k] = true; out.push(k); }
}
return out.join(''\n'');', 'ALaDemande', 1, 23, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('1049de94-2c4a-469d-b158-02e39efb9a22', 'Lines to SQL list (''a'', ''b'')', 'var lines = input.split(/\r?\n/), out = [];
for (var i = 0; i < lines.length; i++) {
  var v = lines[i].trim();
  if (v.length > 0) { out.push("''" + v.replace(/''/g, "''''") + "''"); }
}
return out.join('', '');', 'ALaDemande', 1, 24, NULL);

INSERT INTO script
    (id, name, code, execution_mode, is_enabled, order_index, last_used_at)
VALUES ('c54f59a0-9c42-4b75-9177-d0cf386f270f', 'Number lines', 'var lines = input.split(/\r?\n/), w = String(lines.length).length, out = [];
for (var i = 0; i < lines.length; i++) {
  var n = String(i + 1);
  while (n.length < w) { n = '' '' + n; }
  out.push(n + ''. '' + lines[i]);
}
return out.join(''\n'');', 'ALaDemande', 1, 25, NULL);

INSERT INTO schema_version (version, name) VALUES (12, 'seed_transform_rules_scripts');
