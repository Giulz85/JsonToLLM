# JsonToLLM

**JsonToLLM** is a lightweight and flexible .NET library designed to transform JSON structures into formats suitable for Generative AI (GenAI) applications.
Often, APIs are not originally designed with GenAI in mind — they expose data in complex, verbose formats, include technical fields irrelevant for language models, or use naming conventions that are not natural or conversational.

**JsonToLLM** provides a simple and declarative way to reshape these API responses into **LLM-friendly formats**, using a template syntax that makes transformations readable, maintainable, and transparent.

With JsonToLLM, you can:

* Remove unnecessary or verbose data fields
* Rename fields to natural, descriptive names
* Flatten nested JSON structures
* Reformat and localize values (dates, units, etc.)
* Build readable data structures that LLMs can easily understand

---

## 🚀 Features

* Transform JSON using a declarative template syntax
* Support for embedded expressions like `@value(path)`, `@formatdate()` and `@lookup()`
* Pluggable lookup tables (`ILookupProvider`) loaded at startup and optionally refreshed when stale, e.g. from a database or Azure Table Storage
* Powerful iteration through `@operator: each`
* Works with nested objects and arrays
* Easily extensible through a clean architecture (`IExpressionEngine`, `IFactoryOperator`)

---

## 🧹 Installation

```bash
dotnet add package JsonToLLM
```

or include the project in your solution and reference it directly.

---

## ⚙️ Usage

### Basic transformation

```csharp
using Newtonsoft.Json.Linq;
using JsonToLLM;
using JsonToLLM.Model;

// Create source and template
var source = JObject.Parse(@"{ \"foo\": \"bar\" }");
var template = JObject.Parse(@"{ \"result\": \"@value(foo)\" }");

// Create context
var ctx = TemplateContext.Create(source, source);

// Transform
var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output: { "result": "bar" }
```

---

### Combine multiple values

```csharp
var source = JObject.Parse(@"{ 'prop1':'value1', 'prop2':'value2' }");
var template = JObject.Parse(@"{ 'result': '@value(prop1)@value(prop2)' }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output: { "result": "value1value2" }
```

---

### Access nested fields

```csharp
var source = JObject.Parse(@"{ 'prop1':'value1', 'object1': { 'prop2':'value2'} }");
var template = JObject.Parse(@"{ 'result': '@value($.prop1)@value($.object1.prop2)' }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output: { "result": "value1value2" }
```

---

### Format dates

```csharp
var source = JObject.Parse(@"{ 'originalDate':'29-05-2025'}");
var template = JObject.Parse(@"{ 'formatedDate': '@formatdate(@value($.originalDate),dd-MM-yyyy,dd/MM/yyyy)' }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output: { "formatedDate": "29/05/2025" }
```

---

### Combine text and expressions

```csharp
var source = JObject.Parse(@"{ 'name':'giuliano', 'secondName':'arru', 'address': { 'city':'saronno'} }");
var template = JObject.Parse(@"{ 'result1': 'The customer @value($.name) @value($.secondName) lives in @value($.address.city)' }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output: { "result1": "The customer giuliano arru lives in saronno" }
```

---

### Iterate over arrays with `@operator: each`

#### Objects as elements

```csharp
var source = JObject.Parse(@"{ 'array': [ { 'prop':'value'}, { 'prop':'value1'}, { 'prop':'value2'} ]}");
var template = JObject.Parse(@"{ 'result': { '@operator':'each','@path':'array','@element':{ 'field': '@value(prop)' } } }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output:
// {
//   "result": [
//     { "field": "value" },
//     { "field": "value1" },
//     { "field": "value2" }
//   ]
// }
```

#### Strings as elements

```csharp
var source = JObject.Parse(@"{ 'customers': [ { 'name':'giuliano', 'secondName':'arru'}, { 'name':'mario', 'secondName':'rossi'} ]}");
var template = JObject.Parse(@"{ 'result': { '@operator':'each','@path':'customers','@element': 'Customer @value(name) @value(secondName)' } }");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output:
// {
//   "result": [
//     "Customer giuliano arru",
//     "Customer mario rossi"
//   ]
// }
```

---

### Nested `each` operators

```csharp
var source = JObject.Parse(@"{ 'customers': [ { 'name':'mario', 'secondName':'rossi', 'counters':[{'amount':3, 'unit':'euro', 'date': '29-05-2025'}, {'amount':4, 'unit':'dollar', 'date': '29-05-2025'}] } ]}");
var template = JObject.Parse(@"{ 'result': {
    '@operator':'each',
    '@path':'customers',
    '@element': {
        'customer':'@value(name) @value(secondName)',
        'counters': {
            '@operator':'each',
            '@path':'counters',
            '@element': 'Speso @value(amount) @value(unit) in data @formatdate(@value(date),dd-MM-yyyy,dd/MM/yyyy)'
        }
    }
}} ");
var ctx = TemplateContext.Create(source, source);

var transformer = new TemplateEngine(new ExpressionEngine(), new FactoryOperator());
var result = transformer.Transform(template, ctx);

// Output:
// {
//   "result": [
//     {
//       "customer": "mario rossi",
//       "counters": [
//         "Speso 3 euro in data 29/05/2025",
//         "Speso 4 dollar in data 29/05/2025"
//       ]
//     }
//   ]
// }
```

---

### Lookups with `@lookup`

`@lookup(lookupName, key, defaultValue)` translates a code into a label using a named lookup table.
If the lookup or the key does not exist, `defaultValue` is returned.

```json
{ "payment": "@lookup(paymentMethods, @value(method), Unknown)" }
```

With `method = "DC"` and a `paymentMethods` lookup containing `DC -> Debit card`, the result is `"Debit card"`.
With an unknown code (or an unknown lookup name) the result is `"Unknown"`.

* The lookup name is **case-insensitive**; the key is an **exact** match.
* Whitespace around the arguments is ignored; use backticks for literals, e.g. `` `a b` ``.
* If the default is omitted, the string `"null"` is returned (same behavior as `@value`).

#### Providing lookups

Implement `ILookupProvider` once per lookup table and register it in DI. Providers can be async (database, HTTP, Table Storage, ...); a synchronous source can simply return `Task.FromResult(...)`.

```csharp
public class PaymentMethodsProvider : ILookupProvider
{
    public string LookupName => "paymentMethods";

    // Optional: consider the data stale after 5 minutes (default: null = load once at startup)
    public TimeSpan? RefreshInterval => TimeSpan.FromMinutes(5);

    public Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>
        {
            ["DC"] = "Debit card",
            ["CC"] = "Credit card"
        });
}

// Program.cs
services.AddLookupProvider<PaymentMethodsProvider>();
services.AddJsonToLLM(configuration);   // registers ILookupCatalog and loads it at host startup
```

All lookups are loaded when the host starts (via a hosted service), so a lookup that fails to load makes the application fail fast at startup instead of in the middle of a request. Lookup names must be unique across providers.

#### Keeping lookups up to date

* **`RefreshInterval`** – how long loaded data is considered fresh (default `null` = never stale). The catalog remembers when each lookup was loaded. When a `@lookup` read finds the data older than the interval, it **reloads first and answers from the fresh data**; concurrent readers of that lookup wait for the single reload, and the new data replaces the old one atomically. There is no timer or background thread: a lookup that nobody reads is not reloaded.
* **Failures** – if the reload fails, a warning is logged (via `ILogger<LookupCatalog>`) and the **stale data keeps being served**; the next reload attempt happens one interval later, so a down source isn't hit by every read.
* **`ILookupCatalog.RefreshAsync(lookupName?)`** – forces a reload on demand (e.g. from an admin endpoint or when you receive a "data changed" message). Pass a name to reload one lookup, or nothing to reload all of them (all-or-nothing). If it fails the exception is thrown and the previous data is kept.

Because `@lookup` evaluation is synchronous, the read that finds expired data blocks while the provider loads, so keep providers fast and give them a timeout. Providers are called repeatedly, so keep them cheap and idempotent. In multi-instance deployments instances may briefly disagree. Lazy refresh works with or without a generic host.

If you don't use a generic host (console app, tests), initialize the catalog yourself before evaluating expressions:

```csharp
var catalog = new LookupCatalog(new ILookupProvider[] { new PaymentMethodsProvider() });
await catalog.InitializeAsync();

var engine = new ExpressionEngine(catalog);
```

Using `@lookup` without a catalog, or before the catalog is initialized, throws an `InvalidOperationException`.

---

## 🧠 Architecture Overview

* **TemplateEngine** – the main orchestrator that parses the template and executes transformations.
* **ExpressionEngine** – evaluates inline expressions such as `@value()`, `@formatdate()` and `@lookup()`.
* **LookupCatalog** – in-memory snapshot of all registered `ILookupProvider` lookups, used by `@lookup()`.
* **FactoryOperator** – handles higher-level operators such as `@operator: each`.
* **TemplateContext** – carries the input and contextual data during the transformation.

---

## 🤪 Running Tests

```bash
dotnet test
```

---

## 📄 License

MIT License – see the [LICENSE](LICENSE) file for details.
