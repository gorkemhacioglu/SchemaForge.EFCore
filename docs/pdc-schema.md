# PDC (Persistence Data Contract) schema

A PDC is a JSON document that declaratively describes the entities, properties,
keys, indexes, and relationships that SchemaForge.EFCore turns into EF Core
Code First models.

## Top level

| Field           | Type     | Required | Default        | Description                                     |
| --------------- | -------- | -------- | -------------- | ----------------------------------------------- |
| `namespace`     | string   | no       | `"Generated"`  | C# namespace for all generated files.           |
| `dbContextName` | string   | no       | `"AppDbContext"` | Name of the generated `DbContext` class.      |
| `entities`      | array    | yes      | —              | The entities to generate.                       |
| `enums`         | array    | no       | `[]`           | Enum definitions to generate as C# enums.       |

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
| `primaryKey`    | array  | no       | `[]`      | Property names forming the primary key.     |
| `indexes`       | array  | no       | `[]`      | Indexes.                                    |
| `relationships` | array  | no       | `[]`      | Relationships declared from this entity.    |

## Property

| Field          | Type    | Required | Default  | Description                                    |
| -------------- | ------- | -------- | -------- | ---------------------------------------------- |
| `name`         | string  | yes      | —        | Property (and default column) name.            |
| `type`         | string  | no       | `string` | See [types](#types).                           |
| `required`     | boolean | no       | `false`  | Non-nullable property (`IsRequired`).          |
| `maxLength`    | integer | no       | (none)   | `HasMaxLength` for strings.                    |
| `precision`    | integer | no       | `18`     | `HasPrecision` for decimals.                   |
| `scale`        | integer | no       | `2`      | `HasPrecision` for decimals.                   |
| `column`       | string  | no       | (none)   | Explicit SQL column name.                      |
| `columnType`   | string  | no       | (none)   | Explicit SQL column type (`HasColumnType`).        |
| `defaultValue` | string  | no       | (none)   | Default value literal (`HasDefaultValue`).     |
| `enumType`     | string  | no       | (none)   | C# enum type name when `type` is `enum`.       |

### Types

`string`, `int`, `long`, `short`, `guid`, `bool`, `decimal`, `double`,
`float`, `dateTime`, `dateTimeOffset`, `byte[]`, `enum`.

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
| `inverseNavigation`   | string  | no       | entity name   | Navigation on the dependent entity.          |
| `foreignKey`          | array   | no       | `[]`          | FK property names on the dependent entity.   |
| `required`            | boolean | no       | `true`        | Required relationship.                       |
| `deleteBehavior`      | string  | no       | `Cascade`     | `Cascade`, `Restrict`, `NoAction`, `SetNull`, `ClientCascade`, `ClientSetNull`. |
| `joinTable`           | string  | no       | (none)        | Join-table name for `many-to-many`.          |

Foreign-key properties must be declared explicitly as properties on the
dependent entity; SchemaForge validates that they exist.
