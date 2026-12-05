# ODCS import

SchemaForge.EFCore can bootstrap a PDC from a
[Bitol Open Data Contract Standard](https://bitol-io.github.io/open-data-contract-standard/)
(ODCS) v3.0–v3.2 YAML contract. The ODCS `schema` section is translated into PDC
entities, properties, keys, indexes, and foreign-key relationships; the
document is then fed through the normal generator, so the output is identical
to a hand-written PDC.

```bash
schemaforge-efcore generate --input orders.odcs.yaml --odcs \
  --output ./Models --namespace MyApp.Domain
```

`--odcs` accepts a local file or an HTTP(S) URL, and cannot be combined with
`--openapi`.

```bash
schemaforge-efcore generate \
  --input https://example.com/contracts/orders.odcs.yaml \
  --odcs --output ./Models
```

The same import is available in code through `SchemaForge.EFCore.Import.OdcsImporter`:

```csharp
using SchemaForge.EFCore.Import;

var document = await OdcsImporter.ImportFromFileAsync("orders.odcs.yaml", "MyApp.Domain");
```

## Validation

The importer requires:

- `apiVersion` matching a v3.0.x, v3.1.x, or v3.2.x semantic version (for
  example `v3.1.0`). Later versions (v3.3+, v4) are rejected explicitly rather
  than being imported with unknown semantics;
- `kind: DataContract`;
- a non-empty `schema` array containing at least one table or view.

Errors are reported as `PdcFormatException` with the offending schema object,
property, or reference in the message.

## What is imported

Only the `schema` section is read. Servers, quality, pricing, team, SLA, and
every other ODCS section are ignored.

| ODCS | PDC | Notes |
| ---- | --- | ----- |
| schema object with `physicalType: table` or `view`, or no physical type | entity | The logical `name` becomes the entity and class name. `physicalName` becomes the table name. |
| schema object with `physicalType: topic` or `file` | (skipped) | Only relational objects are generated. |
| `properties` | properties | Each property must have a `name`. `physicalName` becomes the column name. |
| `required` | `required` | Defaults to `false` when omitted. |
| `unique` | unique index | Added for non-key properties. Primary-key columns are already unique. |
| `primaryKey` + `primaryKeyPosition` | `primaryKey` | Ordered by position; ties keep declaration order. |
| schema-level `relationships` | one-to-many relationships | `from` and `to` may each be a scalar or an equally sized array (composite key). |
| property-level `relationships` | one-to-many relationships | `from` is the declaring property; `to` must reference exactly one column. |

Relationships accept ODCS shorthand (`table.column`) or fully qualified
(`section/id/properties/id`) references. In a fully qualified reference the
final segment is matched against the target property's `id` when one is
declared, and against its `name` otherwise; the official examples reference
properties by name. A relationship is stored on the principal (referenced)
entity with the foreign-key properties on the dependent (entity that owns
`from`) and `required` set when every foreign-key property is required.
References to external files (`contract.yaml#...`) or to undefined objects are
skipped, so contracts that mention other data products still import.

Navigation property names are derived deterministically from the related
entity name. On a collision with a property or another navigation, `Via` plus
the first foreign-key property is appended (for example `OrdersViaCustomerId`).

### Foreign-key normalization

ODCS allows the same relationship to be declared more than once — commonly a
schema-level composite `foreignKey` plus a property-level shorthand for its
first column, as in the upstream `full-example.odcs.yaml`. EF Core would build
an invalid model from both, so the importer normalizes relationships before
generating:

- exact duplicate relationships (same dependent/principal properties) are
  collapsed;
- a relationship whose property set is a strict subset of another relationship
  between the same dependent and principal is dropped (the redundant
  property-level shorthand is folded into the composite key);
- composite pairs are reordered to match the principal's
  `primaryKeyPosition` order. EF Core pairs composite foreign-key columns by
  position, so without this a valid contract could silently map the wrong
  columns;
- a foreign key that targets only part of the principal primary key, a column
  that is not in the primary key, or a duplicate target column is rejected.
  PDC has no alternate keys, so `unique: true` columns are not valid foreign-key
  targets;
- a foreign key whose dependent and principal properties map to different PDC
  types is rejected.

These checks make an invalid EF Core model impossible to generate from a valid
ODCS contract; each rejection names the offending relationship and explains
why.

### Primary key fallback

If a schema object marks no primary key, the importer mirrors the OpenAPI
importer:

1. a property named `Id`, or `<EntityName>Id`, is promoted and marked required;
2. otherwise a required `Id` property of type `guid` is synthesized.

This keeps views and key-less tables valid for EF Core.

## Type mapping

ODCS logical types are mapped to the PDC scalar types. Physical types are used
for length, precision, and as a fallback when `logicalType` is omitted; they are
not emitted as `HasColumnType`.

| ODCS | PDC | Lossy? |
| ---- | --- | ------ |
| `string` | `string` | `maxLength` from `logicalTypeOptions` or `varchar(n)`/`char(n)`. |
| `string` with format `uuid` | `guid` | |
| `string` with format `byte`/`binary` | `byte[]` | |
| `date` | `dateTime` | The time part is not meaningful. |
| `timestamp` | `dateTime`, or `dateTimeOffset` when `timezone: true` | |
| `time` | `string` | PDC has no time-of-day type. |
| `number` | `decimal` | Precision/scale come from `decimal(p,s)`/`numeric(p,s)`. |
| `number` with format `f32` | `float` | |
| `number` with format `f64` | `double` | |
| `integer` format `i8`, `i16`, `u8` | `short` | Width and signedness are not preserved exactly. |
| `integer` format `i32`, `u16` | `int` | |
| `integer` format `i64`, `u32` | `long` | |
| `integer` format `i128`, `u64`, `u128` | `decimal` | |
| `boolean` | `bool` | |
| `array` of a scalar | scalar type + `[]` | One array level. `maxLength` is preserved for `string[]`. |
| `array` without `items` | `string[]` | ODCS allows omitting `items`; the element type is unspecified, so it defaults to `string` (the same default as an unknown scalar type). |
| `map` (v3.2) | `string` | PDC has no dictionary type: the map is stored as JSON text. Key/value types and the physical `MAP<...>` type are not preserved. |
| `vector` (v3.2) | scalar array (`float[]` by default) | `logicalTypeOptions.elementType`: `float32`/`float16`/`bfloat16` → `float[]`, `float64` → `double[]`, `int8`/`uint8` → `short[]`, `binary` → `byte[]`. Dimensions are not enforced. |

When `logicalType` is absent, common physical types are inferred (`varchar(n)`,
`text`, `uuid`, `bytea`/`blob`, `smallint`/`int`/`bigint`, `real`/`double`,
`decimal(p,s)`, `boolean`, `date`, `timestamp`, and so on); anything unknown
defaults to `string`.

## Limitations

- Nested `logicalType: object` properties, arrays of objects, nested arrays, and
  arrays of binary values are rejected with a clear error. Declare nested
  objects as separate schema objects or flatten them in the contract. Arrays of
  `map`/`vector` properties are rejected for the same reason. An `array` without
  `items` is accepted (ODCS makes `items` optional) and imported as `string[]`.
- Foreign keys must target the principal's full primary key. A foreign key to a
  `unique: true` column is rejected because PDC has no alternate keys; add the
  surrogate key to the principal table instead.
- Relationships are always generated as one-to-many with a foreign key on the
  dependent side. ODCS relationship cardinality metadata beyond that is not
  modeled.
- External cross-file references are skipped rather than downloaded.
- Views are generated as entities mapped to their physical name; view-specific
  metadata is not represented in PDC.
- ODCS v3.2 property-level `enum` metadata is validated only as YAML; the
  property keeps its scalar type and no PDC enum is generated, because the enum
  is an allowed-value constraint rather than a storage type. The constraint is
  not emitted as an EF Core check constraint. ODCS v3.0/v3.1 have no enum
  metadata.
- `map` and `vector` values are stored lossily as described in the type table;
  they are accepted so v3.2 contracts import, not to model native
  dictionary/vector columns.
- Data annotations cannot express composite foreign keys. Use configuration
  classes (the default) rather than `--no-configurations` with contracts that
  contain them.

## Example

```yaml
apiVersion: v3.1.0
kind: DataContract
schema:
  - name: customers
    physicalType: table
    properties:
      - name: customer_id
        logicalType: integer
        logicalTypeOptions: { format: i64 }
        primaryKey: true
        primaryKeyPosition: 1
        required: true
      - name: email
        logicalType: string
        physicalType: varchar(255)
        required: true
        unique: true
  - name: orders
    physicalType: table
    properties:
      - name: order_id
        logicalType: integer
        logicalTypeOptions: { format: i64 }
        primaryKey: true
        primaryKeyPosition: 1
        required: true
      - name: customer_id
        logicalType: integer
        logicalTypeOptions: { format: i64 }
        required: true
        relationships:
          - type: foreignKey
            to: customers.customer_id
```

Generating from this contract produces `Customers`, `Orders`,
`CustomersConfiguration` (with `HasMany(x => x.Orders)`) and
`OrdersConfiguration`, plus a `DbContext`.
