#!/usr/bin/env python3
"""Generates the C# part of the client from the contract: scripts/generate.py [contract.json] [output directory]

Writes src/ExponentialCMS.Client/Generated/: the models (Models.g.cs), the System.Text.Json source generation context
(ExponentialJsonContext.g.cs) and one method pair per operation (ExponentialClient.Operations.g.cs). The output only
depends on the contract, so CI regenerates it and fails when the committed files differ. Never edit the generated
files: change this script (or the contract) and run it again. Python 3.9+, standard library only.
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# CONTRACT=core|extended picks the kernel document (scripts/sync-contract.sh); this client defaults to extended
CONTRACT_NAME = os.environ.get("CONTRACT", "extended")
if CONTRACT_NAME not in ("core", "extended"):
    sys.exit(f"FAIL CONTRACT={CONTRACT_NAME}: use core or extended")
CONTRACT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "schema", f"exponential-{CONTRACT_NAME}.openapi.json")
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(ROOT, "src", "ExponentialCMS.Client", "Generated")
NAMESPACE = "ExponentialCMS.Client"

# Schema names that would collide with types of the System namespace in code that imports both.
TYPE_NAMES = {"Version": "ContractVersion", "Range": "RangeOption"}
# Enumerations of shared parameters, by the name of the parameter in components/parameters.
PARAMETER_ENUM_NAMES = {"Sort": "SortField", "Order": "SortOrder"}
# Parameter names that are C# keywords or read badly as one.
PARAMETER_NAMES = {"class": "classes"}
# The C# keywords: any other parameter named like one is written as a verbatim identifier (@object, @checked).
CS_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
    "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
    "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
    "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
    "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof",
    "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong",
    "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
}


def parameter_name(wire):
    """The C# name of a parameter: PARAMETER_NAMES, else camel case, a keyword as a verbatim identifier."""
    name = PARAMETER_NAMES.get(wire, camel(wire))
    return "@" + name if name in CS_KEYWORDS else name
# Query parameters that fall back to a client option when the caller passes none.
PARAMETER_DEFAULTS = {"lang": "Options.Language", "imageAliases": "Options.ImageAliases"}
VALUE_TYPES = {"long", "int", "double", "bool", "DateTimeOffset", "JsonElement"}

doc = json.load(open(CONTRACT, encoding="utf-8"))
schemas = doc.get("components", {}).get("schemas", {})
schema_hash = doc["info"].get("x-exponential-schema-hash", "")

classes = {}  # C# class name -> dict(description, base, props, source)
enums = {}  # C# enum name -> (description, [values])
constants = {}  # C# static class name -> (description, [values])


def pascal(name):
    parts = re.split(r"[^A-Za-z0-9]+", name)
    out = ""
    for part in parts:
        if not part:
            continue
        if part.isupper() and len(part) > 1:
            part = part.lower()
        out += part[0].upper() + part[1:]
    if out and out[0].isdigit():
        out = "_" + out
    return out


def camel(name):
    p = pascal(name)
    return p[0].lower() + p[1:] if p else p


def type_name(schema_name):
    return TYPE_NAMES.get(schema_name, pascal(schema_name))


def xml(text):
    return (text or "").replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def doc_lines(text, indent):
    lines = xml(text).strip().splitlines() or [""]
    return "\n".join(f"{indent}/// {line.strip()}".rstrip() for line in lines)


def ref_name(ref):
    return type_name(ref.split("/")[-1])


def split_nullable(schema):
    """The schema without its null alternative, and whether null is allowed."""
    if "oneOf" in schema or "anyOf" in schema:
        options = schema.get("oneOf") or schema.get("anyOf")
        rest = [o for o in options if o.get("type") != "null"]
        if len(rest) == 1:
            merged = dict(rest[0])
            if "description" in schema:
                merged.setdefault("description", schema["description"])
            return merged, len(rest) != len(options)
        return {}, len(rest) != len(options)
    t = schema.get("type")
    if isinstance(t, list):
        rest = [x for x in t if x != "null"]
        s = dict(schema)
        s["type"] = rest[0] if len(rest) == 1 else None
        return s, "null" in t
    return schema, False


def cs_type(schema, owner, prop):
    """(C# type without ?, nullable) for a property schema; inline objects become classes named owner + prop."""
    schema, nullable = split_nullable(schema)
    if "$ref" in schema:
        return ref_name(schema["$ref"]), nullable
    t = schema.get("type")
    if t == "string":
        if schema.get("format") == "date-time":
            return "DateTimeOffset", nullable
        return "string", nullable
    if t == "integer":
        return "long", nullable
    if t == "number":
        return "double", nullable
    if t == "boolean":
        return "bool", nullable
    if t == "array":
        item, _ = cs_type(schema.get("items", {}), owner, prop + "Item")
        item_schema, item_nullable = split_nullable(schema.get("items", {}))
        if item_nullable and "$ref" not in item_schema:
            item += "?"
        return f"List<{item}>", nullable
    if t == "object" or "properties" in schema or "allOf" in schema:
        if schema.get("properties") or schema.get("allOf"):
            name = owner + pascal(prop)
            add_class(name, schema)
            return name, nullable
        return "Dictionary<string, JsonElement>", nullable
    return "JsonElement", nullable


def add_class(name, schema):
    if name in classes:
        return
    entry = {"description": schema.get("description", ""), "base": None, "props": []}
    classes[name] = entry
    parts = schema.get("allOf", [])
    own = [schema] if "properties" in schema else []
    for part in parts:
        if "$ref" in part and entry["base"] is None:
            entry["base"] = ref_name(part["$ref"])
        else:
            own.append(part)
    for part in own:
        required = set(part.get("required", []))
        for prop, prop_schema in part.get("properties", {}).items():
            cs, nullable = cs_type(prop_schema, name, prop)
            base_schema, _ = split_nullable(prop_schema)
            if prop not in required:
                nullable = True
            member = pascal(prop)
            if member == name:
                member += "Value"
            values = base_schema.get("enum") or prop_schema.get("enum")
            if values and cs == "string":
                constants[name + pascal(prop) + "s"] = (
                    f"The values of <see cref=\"{name}.{member}\"/> the contract names.",
                    [v for v in values if v is not None],
                )
            entry["props"].append({
                "json": prop,
                "name": member,
                "type": cs,
                "nullable": nullable,
                "description": prop_schema.get("description") or base_schema.get("description") or "",
            })


for schema_name, schema in schemas.items():
    add_class(type_name(schema_name), schema)


def property_code(p):
    t = p["type"]
    if p["nullable"]:
        decl, init = t + "?", ""
    elif t == "string":
        decl, init = t, " = string.Empty;"
    elif t in VALUE_TYPES:
        decl, init = t, ""
    else:
        decl, init = t, f" = new {t}();"
    summary = p["description"] or f"The {p['json']} value of the answer."
    return (f"        /// <summary>\n{doc_lines(summary, '        ')}\n        /// </summary>\n"
            f"        [JsonPropertyName(\"{p['json']}\")]\n"
            f"        public {decl} {p['name']} {{ get; set; }}{init}\n")


HEADER = f"""// <auto-generated>
// Generated by scripts/generate.py from the Exponential {CONTRACT_NAME} contract (schema {schema_hash}). Do not edit.
// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
// </auto-generated>
#nullable enable
"""

# Operations.
def resolve(obj):
    while "$ref" in obj:
        path = obj["$ref"].lstrip("#/").split("/")
        node = doc
        for key in path:
            node = node[key]
        obj = node
    return obj


operations = []
for path, item in doc.get("paths", {}).items():
    for method in ("get", "post", "put", "patch", "delete"):
        op = item.get(method)
        if not op:
            continue
        params = []
        if_match = False
        for raw in item.get("parameters", []) + op.get("parameters", []):
            ref = raw.get("$ref", "")
            p = resolve(raw)
            if p["in"] == "header":
                # If-Match makes a write conditional (412 when what it changes has changed since it was read): the
                # transport sends it the same way as If-None-Match, which comes from a 304 answer below.
                if p["name"].lower() == "if-match":
                    if_match = True
                continue
            schema = p.get("schema", {})
            name = parameter_name(p["name"])
            if schema.get("enum"):
                component = ref.split("/")[-1] if ref else None
                enum = PARAMETER_ENUM_NAMES.get(component) if component else None
                enum = enum or pascal(op["operationId"]) + pascal(p["name"])
                enums[enum] = (p.get("description", ""), schema["enum"])
                cs = enum
            elif schema.get("type") == "integer":
                cs = "long" if p["name"].endswith("Id") else "int"
            elif schema.get("type") == "boolean":
                cs = "bool"
            else:
                cs = "string"
            params.append({"wire": p["name"], "in": p["in"], "name": name, "type": cs,
                           "required": bool(p.get("required")) or p["in"] == "path",
                           "description": p.get("description", ""), "enum": bool(schema.get("enum"))})
        body = None
        request_body = op.get("requestBody")
        if request_body:
            body_schema = request_body.get("content", {}).get("application/json", {}).get("schema")
            if body_schema is None:
                sys.exit(f"FAIL {op['operationId']}: only application/json request bodies are supported")
            if "$ref" in body_schema:
                body_type = ref_name(body_schema["$ref"])
            else:
                body_type = pascal(op["operationId"]) + "Request"
                add_class(body_type, body_schema)
            body = {"type": body_type, "required": bool(request_body.get("required")),
                    "description": request_body.get("description", "")}
        ok = op.get("responses", {}).get("200", {})
        schema = ok.get("content", {}).get("application/json", {}).get("schema", {})
        result = ref_name(schema["$ref"]) if "$ref" in schema else "JsonElement"
        operations.append({"id": op["operationId"], "path": path, "method": method.upper(), "params": params, "body": body,
                           "summary": op.get("summary", ""), "description": op.get("description", ""),
                           "result": result, "notModified": "304" in op.get("responses", {}), "ifMatch": if_match})

# The models, after the operations: a request body that is not a component becomes a class of its own.
models = [HEADER, "using System;\nusing System.Collections.Generic;\nusing System.Text.Json;\nusing System.Text.Json.Serialization;\n",
          f"namespace {NAMESPACE}\n{{"]
for name, c in classes.items():
    base = f" : {c['base']}" if c["base"] else ""
    summary = c["description"] or f"The {name} value of the contract."
    body = "\n".join(property_code(p) for p in c["props"])
    models.append(f"    /// <summary>\n{doc_lines(summary, '    ')}\n    /// </summary>\n"
                  f"    public partial class {name}{base}\n    {{\n{body}    }}\n")
for name, (description, values) in constants.items():
    members = "\n".join(f"        /// <summary><c>{xml(v)}</c></summary>\n        public const string {pascal(v)} = \"{v}\";\n"
                        for v in values)
    models.append(f"    /// <summary>{description}</summary>\n    public static class {name}\n    {{\n{members}    }}\n")

for name, (description, values) in enums.items():
    members = "\n".join(f"        /// <summary><c>{xml(v)}</c></summary>\n        {pascal(v)},\n" for v in values)
    cases = "\n".join(f"                {name}.{pascal(v)} => \"{v}\"," for v in values)
    models.append(f"    /// <summary>\n{doc_lines(description, '    ')}\n    /// </summary>\n"
                  f"    public enum {name}\n    {{\n{members}    }}\n")
    models.append(f"    internal static partial class QueryValues\n    {{\n"
                  f"        internal static string? ToQueryValue(this {name}? value) => value switch\n        {{\n"
                  f"{cases}\n                _ => null,\n        }};\n    }}\n")
models.append("}\n")

ops = [HEADER, "using System;\nusing System.Collections.Generic;\nusing System.Text.Json;\nusing System.Threading;\n"
       "using System.Threading.Tasks;\n", f"namespace {NAMESPACE}\n{{", "    public sealed partial class ExponentialClient\n    {"]
for op in operations:
    params = sorted(op["params"], key=lambda p: not p["required"])
    sig, args, query = [], [], []
    body = op["body"]
    required_count = len([p for p in params if p["required"]])
    for i, p in enumerate(params):
        if body and i == required_count:
            sig.append(f"{body['type']} body" if body["required"] else f"{body['type']}? body = null")
            args.append("body")
        t = p["type"]
        sig.append(f"{t} {p['name']}" if p["required"] else f"{t}? {p['name']} = null")
        args.append(p["name"])
        if p["in"] == "query":
            value = p["name"] + (".ToQueryValue()" if p["enum"] and not p["required"] else "")
            if p["wire"] in PARAMETER_DEFAULTS:
                value = f"{value} ?? {PARAMETER_DEFAULTS[p['wire']]}"
            query.append(f"            queryParameters.Add(\"{p['wire']}\", {value});")
    if body and len(params) == required_count:
        sig.append(f"{body['type']} body" if body["required"] else f"{body['type']}? body = null")
        args.append("body")
    path_expr = '"' + re.sub(r"\{([^}]+)\}", lambda m: '" + PathSegment(' + parameter_name(m.group(1)) + ') + "', op["path"].lstrip("/")) + '"'
    path_expr = path_expr.replace(' + ""', "")
    pdocs = "\n".join(f"        /// <param name=\"{p['name'].lstrip('@')}\">{xml(p['description'])}</param>" for p in params)
    if body:
        body_doc = f"        /// <param name=\"body\">The request body, sent as JSON. {xml(body['description'])}</param>".replace(" </param>", "</param>")
        pdocs = body_doc + ("\n" + pdocs if pdocs else "")
    body_expr = (f"body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body, ExponentialJsonContext.Default.{body['type']})"
                 if body else "null")
    name = pascal(op["id"])
    summary = doc_lines(op["summary"] or op["id"], "        ")
    remarks = f"        /// <remarks>\n{doc_lines(op['description'], '        ')}\n        /// </remarks>\n" if op["description"] else ""
    exc = ("        /// <exception cref=\"ExponentialApiException\">The server answered with an error (an RFC 9457 problem); "
           "the subclass names the kind (<see cref=\"ExponentialNotFoundException\"/> ...).</exception>")
    ct = "CancellationToken cancellationToken = default"
    nm = ", string? ifNoneMatch = null" if op["notModified"] else ""
    nm_doc = ("\n        /// <param name=\"ifNoneMatch\">The ETag of an answer the caller has: when it is still current, the result "
              "has <see cref=\"ExponentialResponse{T}.NotModified\"/> set and no value.</param>") if op["notModified"] else ""
    im = ", string? ifMatch = null" if op["ifMatch"] else ""
    im_doc = ("\n        /// <param name=\"ifMatch\">The ETag of what the change is about, as the caller read it: when it changed "
              "since, the server answers 412 and nothing is written. Without it the change is not checked.</param>") if op["ifMatch"] else ""
    ct_doc = "        /// <param name=\"cancellationToken\">Cancels the request.</param>"
    result = op["result"]
    ops.append(f"""        /// <summary>
{summary}
        /// </summary>
{remarks}{pdocs + chr(10) if pdocs else ''}{im_doc.lstrip(chr(10)) + chr(10) if im_doc else ''}{ct_doc}
        /// <returns>The answer of <c>{op['method']} {op['path']}</c>.</returns>
{exc}
        public async Task<{result}> {name}Async({', '.join(sig + ([im.lstrip(', ')] if im else []) + [ct])})
        {{
            var response = await {name}WithResponseAsync({', '.join(args + (['ifMatch'] if op['ifMatch'] else []) + (['null'] if op['notModified'] else []) + ['cancellationToken'])}).ConfigureAwait(false);
            return response.Value!;
        }}

        /// <summary>
{summary} With the status and the headers of the answer (ETag, schema hash, cache tags).
        /// </summary>
{pdocs + chr(10) if pdocs else ''}{im_doc.lstrip(chr(10)) + chr(10) if im_doc else ''}{nm_doc.lstrip(chr(10)) + chr(10) if nm_doc else ''}{ct_doc}
        /// <returns>The answer of <c>{op['method']} {op['path']}</c> and its headers.</returns>
{exc}
        public Task<ExponentialResponse<{result}>> {name}WithResponseAsync({', '.join(sig)}{', ' if sig else ''}{im.lstrip(', ') + ', ' if im else ''}{nm.lstrip(', ') + ', ' if nm else ''}{ct})
        {{
            var queryParameters = new QueryBuilder();
{chr(10).join(query)}
            return SendAsync("{op['method']}", {path_expr}, queryParameters, {'ifNoneMatch' if op['notModified'] else 'null'}, {'ifMatch' if op['ifMatch'] else 'null'}, {body_expr}, ExponentialJsonContext.Default.{result}, cancellationToken);
        }}
""".replace("{\n\n            var queryParameters", "{\n            var queryParameters").replace("new QueryBuilder();\n\n", "new QueryBuilder();\n"))
ops.append("    }\n}\n")

serializable = sorted(set(classes) | {f"List<{c}>" for c in classes})
extra = ["JsonElement", "Dictionary<string, JsonElement>", "string", "long", "long?", "double", "double?", "bool", "bool?",
         "DateTimeOffset", "DateTimeOffset?", "List<string>", "List<long>", "List<List<string>>"]
context = [HEADER, "using System;\nusing System.Collections.Generic;\nusing System.Text.Json;\nusing System.Text.Json.Serialization;\n",
           f"namespace {NAMESPACE}\n{{",
           "    /// <summary>\n"
           "    /// The System.Text.Json source generation context of every value of the contract: no reflection, so the client\n"
           "    /// works when trimmed and compiled ahead of time (Native AOT). Pass <c>ExponentialJsonContext.Default.Image</c> (or\n"
           "    /// any other type) to <see cref=\"JsonSerializer\"/> to read a field value yourself.\n"
           "    /// </summary>"]
context += [f"    [JsonSerializable(typeof({t}))]" for t in serializable + extra]
context.append("    public partial class ExponentialJsonContext : JsonSerializerContext\n    {\n    }\n")
context.append(f"    internal static class GeneratedContract\n    {{\n        internal const string SchemaHash = \"{schema_hash}\";\n    }}\n}}\n")

os.makedirs(OUT, exist_ok=True)
files = {"Models.g.cs": "\n".join(models), "ExponentialClient.Operations.g.cs": "\n".join(ops),
         "ExponentialJsonContext.g.cs": "\n".join(context)}
for name, text in files.items():
    with open(os.path.join(OUT, name), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
print(f"PASS generated {len(classes)} models, {len(enums)} enums, {len(operations)} operations from schema {schema_hash}")
