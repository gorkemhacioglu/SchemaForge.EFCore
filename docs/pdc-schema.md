# PDC (Persistence Data Contract) schema

A PDC is a JSON document that declaratively describes the entities, properties,
keys, indexes, and relationships that SchemaForge.EFCore turns into EF Core
Code First models.

## Top level

| Field           | Type     | Required | Default        | Description                                     |
| --------------- | -------- | -------- | -------------- | ----------------------------------------------- |
| `$schema`       | string   | no       | (none)         | Optional URI of the JSON Schema describing PDC documents. |
| `version`       | string   | no       | `"1.0"`        | PDC format version. Only major version `1` is supported. |
| `namespace`     | string   | no       | `"Generated"`  | C# namespace for all generated files.           |
| `dbContextName` | string   | no       | `"AppDbContext"` | Name of the generated `DbContext` class.      |
| `entities`      | array    | yes      | —              | The entities to generate.                       |
| `enums`         | array    | no       | `[]`           | Enum definitions to generate as C# enums.       |

Unknown members are rejected at every level with a `PdcFormatException`, and
collection members such as `entities` may not be `null`. Member names are read
case-insensitively.

## Enum

Each entry defines a C# `enum` referenced by properties whose `type` is `enum`.

| Field    | Type   | Required | Default | Description                                       |
| -------- | ------ | -------- | ------- | ------------------------------------------------- |
| `name`   | string | yes      | —       | C# enum type name.                                |
| `values` | array  | yes      | —       | Enum members (see below); at least one required.  |

A value is either a plain string (the member name) or an object:

| Field   | Type    | Required | Default | Description                          |
| ------- | ------- | -------- | ------- | ------------------------------------ |
| `name`  | string  | yes      | —       | Member name.                         |
| `value` | integer | no       | (none)  | Explicit numeric value.              |

```json
"enums": [
  {
    "name": "OrderStatus",
    "values": [ "Pending", { "name": "Shipped", "value": 10 } ]
  }
]
```

Properties use an enum via `"type": "enum"` and `"enumType": "OrderStatus"`.

## Entity

| Field           | Type   | Required | Default   | Description                                 |
| --------------- | ------ | -------- | --------- | ------------------------------------------- |
| `name`          | string | yes      | —         | C# class name (and default table name).     |
| `table`         | string | no       | `name`    | SQL table name.                             |
| `schema`        | string | no       | (none)    | SQL schema (e.g. `dbo`).                    |
| `properties`    | array  | yes      | `[]`      | Scalar properties.                          |
| `primaryKey`    | array  | yes      | —         | Property names forming the primary key; at least one entry is required. |
| `indexes`       | array  | no       | `[]`      | Indexes.                                    |
| `relationships` | array  | no       | `[]`      | Relationships declared from this entity.    |

## Property

| Field          | Type    | Required | Default  | Description                                    |
| -------------- | ------- | -------- | -------- | ---------------------------------------------- |
| `name`         | string  | yes      | —        | Property name. Also the default SQL column name (see below). |
| `type`         | string  | no       | `string` | See [types](#types).                           |
| `required`     | boolean | no       | `false`  | Non-nullable property (`IsRequired`).          |
| `maxLength`    | integer | no       | (none)   | `HasMaxLength` for strings; must be at least `1`. |
| `precision`    | integer | no       | `18`     | `HasPrecision` for decimals; must be at least `1` and at least `scale`. Applied even when omitted. |
| `scale`        | integer | no       | `2`      | `HasPrecision` for decimals; must be at least `0` and no greater than `precision`. Applied even when omitted. |
| `column`       | string  | no       | (none)   | Explicit SQL column name; overrides `name`.    |
| `columnType`   | string  | no       | (none)   | Explicit SQL column type (`HasColumnType`).        |
| `defaultValue` | string  | no       | (none)   | Type-aware default value literal (`HasDefaultValue`); not supported on collection properties. |
| `enumType`     | string  | no       | (none)   | C# enum type name when `type` is `enum`.       |

### Column names

The PDC `name` is the default SQL column name. The generated C# property is a
PascalCase identifier (for example `sku_code` becomes `SkuCode`), so the
generator emits `HasColumnName("sku_code")` to keep the SQL column name from
following the C# property name. Set `column` to choose a different SQL column
name; it always wins over the default.

### Types

`string`, `int`, `long`, `short`, `guid`, `bool`, `decimal`, `double`,
`float`, `dateTime`, `dateTimeOffset`, `byte[]`, `enum`.

### Default values

`defaultValue` is interpreted according to the property's `type`:

- `string` values become quoted C# string literals; quotes, backslashes, and control
  characters (such as newlines and tabs) are escaped.
- Numeric types become typed literals (`42`, `42L`, `1.5m`, `1.5d`, `1.5f`), and
  `bool`, `guid`, `dateTime`, and `dateTimeOffset` become matching CLR expressions.
- `enum` values name a member of `enumType` (a numeric value is emitted as an enum cast).
- `byte[]` values must be base64-encoded.

`defaultValue` is only supported on scalar properties. Collection properties such as
`string[]`, `int[]`, and `enum[]` reject a `defaultValue` because EF cannot apply a
scalar default to a collection; the scalar `byte[]`/`bytes`/`binary` forms remain
supported. A value that cannot be parsed as the declared type raises a
`PdcFormatException` instead of being emitted as an untyped string literal. SQL
defaults can only be configured fluently, so when configuration classes are disabled
(`--no-configurations`) a document that declares `defaultValue` is rejected rather
than generated without it.

For `decimal` properties, `precision` and `scale` default independently to `18`
and `2`, so a decimal with neither field still emits `HasPrecision(18, 2)`.
`maxLength` must be at least `1`; `precision` must be at least `1`; and `scale`
must be at least `0` and no greater than the effective precision. Values outside
these bounds are rejected before generation, because the corresponding
`HasMaxLength`/`HasPrecision` call would produce an invalid model or SQL type.

## Index

| Field        | Type    | Required | Default | Description                          |
| ------------ | ------- | -------- | ------- | ------------------------------------ |
| `name`       | string  | no       | (none)  | Database index name.                 |
| `properties` | array   | yes      | —       | Property names (order matters).      |
| `unique`     | boolean | no       | `false` | Unique index.                        |

## Relationship

Declared from the principal ("one") side.

| Field                 | Type    | Required | Default       | Description                                  |
| --------------------- | ------- | -------- | ------------- | -------------------------------------------- |
| `type`                | string  | yes      | `one-to-many` | `one-to-many`, `one-to-one`, `many-to-many`. |
| `target`              | string  | yes      | —             | Related (dependent) entity name.             |
| `navigation`          | string  | no       | pluralized    | Navigation on this (principal) entity.       |
| `inverseNavigation`   | string  | no       | entity name (pluralized for `many-to-many`) | Navigation on the dependent entity. |
| `foreignKey`          | array   | yes for `one-to-many` / `one-to-one` | `[]` | FK property names on the dependent entity.   |
| `required`            | boolean | no       | `true`        | Required relationship (`IsRequired()`).      |
| `deleteBehavior`      | string  | no       | `Cascade`     | Delete behavior applied via `OnDelete` to `one-to-many` and `one-to-one` relationships, and to both join foreign keys of a `many-to-many` relationship: `Cascade`, `Restrict`, `NoAction`, `SetNull`, `ClientCascade`, `ClientSetNull`. |
| `joinTable`           | string  | no       | `<Principal><Target>` | Explicit join entity/table name for `many-to-many`. |

`deleteBehavior` must be one of the six values listed above. Matching is
case-insensitive and surrounding whitespace is ignored; any other value (for
example `"Set Null"` or a typo) is rejected instead of silently falling back to
`Cascade`.

For `one-to-many` and `one-to-one` relationships, at least one foreign-key
property is required. Foreign-key properties must be declared explicitly as
properties on the dependent entity; SchemaForge validates that they exist.

`many-to-many` relationships use an implicit join entity. `navigation` and
`inverseNavigation` default to pluralized collection names (for example
`Post.Tags` and `Tag.Posts`), `joinTable` names the join entity and table
(default `PostTag`), and `deleteBehavior` is applied to both join foreign keys.
`foreignKey` and `required` do not apply to `many-to-many` relationships.

## Validation

SchemaForge validates the document before generating any code and reports
problems as a `PdcFormatException` with a message that names the offending
entity, property, or relationship. The CLI prints these as `Error: …` and exits
with code 1 instead of showing a stack trace. Validation covers:

- **Required structure** — `entities` and the other collection members may not
  be `null`, and collections may not contain `null` entries.
- **Primary keys** — every entity must declare a non-empty `primaryKey`; each
  entry must name a declared property and may not be listed twice.
- **Indexes** — an index must list at least one property, the properties must
  exist, and a property may not appear twice in one index.
- **Enums** — every `enumType` reference must name a declared enum, and an enum
  needs at least one value.
- **Name normalization** — entity names, enum names, property names on the same
  entity, and enum member names must stay unique after normalization to
  PascalCase identifiers (so `order_item` and `OrderItem` collide).
- **Generated names** — generated file names, `DbSet` names (after
  pluralization), and member names on an entity (scalar properties plus incoming
  and outgoing navigations) must be unique.
- **Numeric metadata** — `maxLength` must be at least `1`; `precision` must be at
  least `1`; `scale` must be at least `0` and no greater than the effective
  precision. This rejects values that would otherwise build an invalid EF model
  or SQL type.
- **Default values** — a `defaultValue` is rejected on collection properties
  (`string[]`, `int[]`, `enum[]`, and other element arrays). Scalar `byte[]`,
  `bytes`, and `binary` base64 defaults remain supported.
- **Delete behavior** — `deleteBehavior` must be one of `Cascade`, `Restrict`,
  `NoAction`, `SetNull`, `ClientCascade`, or `ClientSetNull` (case-insensitive,
  surrounding whitespace ignored). Unknown values are rejected rather than
  silently mapped to `Cascade`.
