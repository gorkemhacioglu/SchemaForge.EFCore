namespace SchemaForge.EFCore.Tests;

internal static class OdcsFixtures
{
    /// <summary>
    /// A representative ODCS v3.1.0 contract: two related tables, a composite-key table and
    /// its composite foreign key, a view without a key, and a topic that must be skipped.
    /// </summary>
    public const string ContractYaml = """
        version: 1.2.0
        apiVersion: v3.1.0
        kind: DataContract
        id: orders-contract
        status: active
        name: Orders contract
        domain: sales
        description:
          purpose: Sales orders, customers, and regional stores.
        servers:
          - server: sales-db
            type: postgres
            host: localhost
            port: 5432
            database: sales
            schema: public
        team:
          - name: Data Platform
            role: owner
        slaProperties:
          - property: frequency
            value: 1
            unit: d
        price:
          priceAmount: 0
          priceCurrency: USD
        schema:
          - id: customers_obj
            name: customers
            physicalName: sales_customers
            physicalType: table
            properties:
              - id: customer_id_prop
                name: customer_id
                logicalType: integer
                logicalTypeOptions:
                  format: i64
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - id: email_prop
                name: email
                physicalName: email_address
                logicalType: string
                physicalType: varchar(255)
                required: true
                unique: true
              - id: name_prop
                name: name
                logicalType: string
                logicalTypeOptions:
                  maxLength: 120
          - id: orders_obj
            name: orders
            physicalName: sales_orders
            physicalType: table
            properties:
              - id: order_id_prop
                name: order_id
                logicalType: integer
                logicalTypeOptions:
                  format: i64
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - id: customer_id_prop
                name: customer_id
                logicalType: integer
                logicalTypeOptions:
                  format: i64
                required: true
                relationships:
                  - type: foreignKey
                    to: customers.customer_id
              - id: status_prop
                name: status
                physicalName: order_status
                logicalType: string
                logicalTypeOptions:
                  maxLength: 30
                required: true
                unique: true
              - id: order_date_prop
                name: order_date
                logicalType: date
                required: true
              - id: shipped_at_prop
                name: shipped_at
                logicalType: timestamp
                logicalTypeOptions:
                  timezone: true
              - id: total_prop
                name: total
                logicalType: number
                physicalType: decimal(18,2)
                required: true
              - id: weight_prop
                name: weight
                logicalType: number
                logicalTypeOptions:
                  format: f64
              - id: is_priority_prop
                name: is_priority
                logicalType: boolean
                required: true
              - id: external_ref_prop
                name: external_ref
                logicalType: string
                logicalTypeOptions:
                  format: uuid
              - id: payload_prop
                name: payload
                logicalType: string
                logicalTypeOptions:
                  format: byte
              - id: cutoff_time_prop
                name: cutoff_time
                logicalType: time
              - id: tags_prop
                name: tags
                logicalType: array
                items:
                  logicalType: string
                  logicalTypeOptions:
                    maxLength: 20
              - id: note_prop
                name: note
                logicalType: string
          - id: order_lines_obj
            name: order_lines
            physicalType: table
            properties:
              - id: order_id_prop
                name: order_id
                logicalType: integer
                logicalTypeOptions:
                  format: i64
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - id: line_no_prop
                name: line_no
                logicalType: integer
                logicalTypeOptions:
                  format: i32
                primaryKey: true
                primaryKeyPosition: 2
                required: true
              - id: qty_prop
                name: qty
                logicalType: integer
                logicalTypeOptions:
                  format: i32
                required: true
              - id: unit_price_prop
                name: unit_price
                logicalType: number
                physicalType: decimal(12,4)
                required: true
            relationships:
              - type: foreignKey
                from: order_lines.order_id
                to: orders.order_id
          - id: regions_obj
            name: regions
            physicalType: table
            properties:
              - id: region_code_prop
                name: region_code
                logicalType: string
                physicalType: varchar(3)
                primaryKey: true
                primaryKeyPosition: 2
                required: true
              - id: country_code_prop
                name: country_code
                logicalType: string
                physicalType: varchar(2)
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - id: name_prop
                name: name
                logicalType: string
          - id: stores_obj
            name: stores
            physicalType: table
            properties:
              - id: store_id_prop
                name: store_id
                logicalType: integer
                logicalTypeOptions:
                  format: i32
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - id: country_code_prop
                name: country_code
                logicalType: string
                physicalType: varchar(2)
                required: true
              - id: region_code_prop
                name: region_code
                logicalType: string
                physicalType: varchar(3)
                required: true
            relationships:
              - type: foreignKey
                from:
                  - stores.country_code
                  - stores.region_code
                to:
                  - regions.country_code
                  - regions.region_code
          - id: daily_orders_obj
            name: daily_orders
            physicalType: view
            properties:
              - id: day_prop
                name: day
                logicalType: date
                required: true
              - id: order_count_prop
                name: order_count
                logicalType: integer
                logicalTypeOptions:
                  format: i32
          - id: events_obj
            name: order_events
            physicalType: topic
            properties:
              - name: payload
                logicalType: string
        """;

    /// <summary>
    /// The relational subset of the upstream ODCS v3.1.0 <c>full-example.odcs.yaml</c>.
    /// It declares the same constraint twice: a schema-level composite foreign key and a
    /// property-level foreign key for the first column. EF Core rejects the property-level
    /// relationship because it targets only part of the composite principal key, so the
    /// importer must fold it into the composite relationship.
    /// </summary>
    public const string UpstreamV310RelationalYaml = """
        version: 1.1.0
        status: active
        id: 53581432-6c55-4ba2-a65f-72344a91553a
        kind: DataContract
        apiVersion: v3.1.0
        schema:
          - id: tbl_obj
            name: tbl
            physicalName: tbl_1
            physicalType: table
            relationships:
              - type: foreignKey
                from:
                  - tbl.rcvr_id
                  - tbl.rcvr_cntry_code
                to:
                  - receivers.id
                  - receivers.country_code
            properties:
              - id: txn_ref_dt_prop
                name: transaction_reference_date
                physicalName: txn_ref_dt
                logicalType: date
                physicalType: date
                required: false
              - id: rcvr_id_prop
                name: rcvr_id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(18)
                required: false
                relationships:
                  - to: receivers.id
                    type: foreignKey
              - id: rcvr_cntry_code_prop
                name: rcvr_cntry_code
                logicalType: string
                physicalType: varchar(2)
                required: false
          - id: receivers_obj
            name: receivers
            physicalName: receivers_master
            physicalType: table
            properties:
              - id: receiver_id_prop
                name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(18)
                required: true
                unique: true
              - id: country_code_prop
                name: country_code
                primaryKey: true
                primaryKeyPosition: 2
                logicalType: string
                physicalType: varchar(2)
                required: true
              - id: receiver_name_prop
                name: receiver_name
                logicalType: string
                physicalType: varchar(255)
                required: true
              - id: receiver_type_prop
                name: receiver_type
                logicalType: string
                physicalType: varchar(20)
                required: false
                relationships:
                  - to: receiver_types.type_code
                    type: foreignKey
        """;

    /// <summary>
    /// An ODCS v3.2.0 contract exercising the new property-level <c>enum</c> metadata and the
    /// <c>map</c> and <c>vector</c> logical types, plus the same redundant composite/property
    /// foreign-key pair as the upstream example.
    /// </summary>
    public const string V32RelationalYaml = """
        version: 1.2.0
        status: active
        id: v32-contract
        kind: DataContract
        apiVersion: v3.2.0
        schema:
          - id: tbl_obj
            name: tbl
            physicalType: table
            relationships:
              - type: foreignKey
                from:
                  - tbl.rcvr_id
                  - tbl.rcvr_cntry_code
                to:
                  - receivers.id
                  - receivers.country_code
            properties:
              - id: rcvr_id_prop
                name: rcvr_id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(18)
                relationships:
                  - to: receivers.id
                    type: foreignKey
              - id: rcvr_cntry_code_prop
                name: rcvr_cntry_code
                logicalType: string
                physicalType: varchar(2)
                enum:
                  - value: US
                    label: United States
                  - value: CA
                    label: Canada
                  - value: MX
                    label: Mexico
          - id: receivers_obj
            name: receivers
            physicalType: table
            properties:
              - id: receiver_id_prop
                name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(18)
                required: true
              - id: country_code_prop
                name: country_code
                primaryKey: true
                primaryKeyPosition: 2
                logicalType: string
                physicalType: varchar(2)
                required: true
              - id: receiver_attributes_prop
                name: receiver_attributes
                logicalType: map
                physicalType: "MAP<STRING, STRING>"
                required: false
                map:
                  key:
                    logicalType: string
                  value:
                    logicalType: string
              - id: embedding_prop
                name: embedding
                logicalType: vector
                required: false
                logicalTypeOptions:
                  dimensions: 384
                  elementType: float32
        """;

    /// <summary>
    /// A composite key declared in one order and referenced in another. EF Core pairs
    /// composite foreign-key columns by position, so the importer must rewrite the
    /// relationship to the principal's <c>primaryKeyPosition</c> order.
    /// </summary>
    public const string MismatchedCompositeOrderYaml = """
        apiVersion: v3.1.0
        kind: DataContract
        schema:
          - name: regions
            physicalType: table
            properties:
              - name: region_code
                logicalType: string
                primaryKey: true
                primaryKeyPosition: 2
                required: true
              - name: country_code
                logicalType: string
                primaryKey: true
                primaryKeyPosition: 1
                required: true
              - name: name
                logicalType: string
          - name: stores
            physicalType: table
            properties:
              - name: store_id
                logicalType: integer
                primaryKey: true
                required: true
              - name: region_code
                logicalType: string
                required: true
              - name: country_code
                logicalType: string
                required: true
            relationships:
              - type: foreignKey
                from:
                  - stores.region_code
                  - stores.country_code
                to:
                  - regions.region_code
                  - regions.country_code
        """;

    /// <summary>
    /// The upstream ODCS v3.1.0 <c>docs/examples/schema/relationships.odcs.yaml</c>, reproduced
    /// without the descriptive text. Its fully qualified references name the target property
    /// (for example <c>/schema/products_obj/properties/id</c>) even though those properties
    /// declare no <c>id</c>, so the importer must fall back to property names.
    /// </summary>
    public const string UpstreamV310RelationshipsYaml = """
        apiVersion: v3.1.0
        kind: DataContract
        id: orders_domain
        status: active
        name: Orders Domain
        version: 1.0.0
        schema:
          - id: categories_obj
            name: categories
            physicalName: categories
            logicalType: object
            physicalType: table
            properties:
              - name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(36)
                required: true
          - id: products_obj
            name: products
            physicalName: products
            logicalType: object
            physicalType: table
            properties:
              - name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: category_id
                logicalType: string
                physicalType: varchar(36)
                required: true
                relationships:
                  - to: categories.id
                    type: foreignKey
          - id: customers_obj
            name: customers
            physicalName: customers
            logicalType: object
            physicalType: table
            properties:
              - name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: country_code
                primaryKey: true
                primaryKeyPosition: 2
                logicalType: string
                physicalType: varchar(2)
                required: true
          - id: orders_obj
            name: orders
            physicalName: orders
            logicalType: object
            physicalType: table
            relationships:
              - type: foreignKey
                from:
                  - orders.customer_id
                  - orders.customer_country
                to:
                  - customers.id
                  - customers.country_code
            properties:
              - name: id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: customer_id
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: customer_country
                logicalType: string
                physicalType: varchar(2)
                required: true
              - name: product_id
                logicalType: string
                physicalType: varchar(36)
                required: true
                relationships:
                  - to: schema/products_obj/properties/id
                    type: foreignKey
          - id: order_items_obj
            name: order-items
            physicalName: order_items
            logicalType: object
            physicalType: table
            relationships:
              - type: foreignKey
                from: order-items.order_id
                to: orders.id
              - type: foreignKey
                from: /schema/order_items_obj/properties/product_id
                to: /schema/products_obj/properties/id
            properties:
              - name: order_id
                primaryKey: true
                primaryKeyPosition: 1
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: product_id
                primaryKey: true
                primaryKeyPosition: 2
                logicalType: string
                physicalType: varchar(36)
                required: true
              - name: quantity
                logicalType: integer
                physicalType: int
                required: true
        """;

    /// <summary>
    /// The scalar and array properties of the upstream all-data-types example
    /// (<c>docs/examples/data-types/all-data-types.odcs.yaml</c>). <c>latest_txns</c>
    /// declares <c>logicalType: array</c> with no <c>items</c>, which the ODCS JSON
    /// Schema permits. The file's nested <c>customer_details</c> object is omitted
    /// because nested objects are rejected by design.
    /// </summary>
    public const string UpstreamAllDataTypesYaml = """
        version: 1.0.0
        kind: DataContract
        id: 53581432-6c55-4ba2-a65f-72344a91553a
        status: active
        name: my_table
        dataProduct: my_quantum
        apiVersion: v3.0.2
        schema:
          - name: transactions_tbl
            physicalType: table
            properties:
              - name: account_id
                physicalType: string
                logicalType: string
                logicalTypeOptions:
                  minLength: 11
                  maxLength: 11
                  pattern: ACC[0-9]{8}
              - name: txn_ref_date
                physicalType: date
                logicalType: date
                logicalTypeOptions:
                  format: yyyy-MM-dd
              - name: txn_timestamp
                physicalType: timestamp
                logicalType: timestamp
                logicalTypeOptions:
                  format: "yyyy-MM-dd HH:mm:ss"
              - name: txn_timestamp_tz
                physicalType: timestamp
                logicalType: timestamp
                logicalTypeOptions:
                  format: "yyyy-MM-dd HH:mm:ssZ"
                  timezone: true
                  defaultTimezone: "Australia/Sydney"
              - name: txn_time
                physicalType: time
                logicalType: time
                logicalTypeOptions:
                  format: "HH:mm:ss"
                  timezone: false
              - name: amount
                physicalType: double
                logicalType: number
                logicalTypeOptions:
                  minimum: 0
                  format: f32
              - name: age
                physicalType: int
                logicalType: integer
                logicalTypeOptions:
                  minimum: 18
                  exclusiveMaximum: 100
                  format: i64
              - name: is_open
                physicalType: bool
                logicalType: boolean
              - name: latest_txns
                physicalType: list
                logicalType: array
                logicalTypeOptions:
                  minItems: 0
                  maxItems: 3
                  uniqueItems: true
        """;

    /// <summary>
    /// The vector example from upstream ODCS v3.2.0
    /// (<c>docs/examples/schema/vector.odcs.yaml</c>). Vector options live under
    /// <c>logicalTypeOptions</c>, which is the only conformant shape.
    /// </summary>
    public const string UpstreamV320VectorYaml = """
        version: 1.0.0
        apiVersion: v3.2.0
        kind: DataContract
        id: 8c1d4e7f-2a3b-4c5d-9e0f-1a2b3c4d5e6f
        status: active
        schema:
          - name: tickets
            physicalName: ticket_embeddings
            properties:
              - name: ticket_id
                logicalType: string
                primaryKey: true
                required: true
              - name: body
                logicalType: string
              - name: body_embedding
                logicalType: vector
                physicalType: vector(1536)
                required: true
                logicalTypeOptions:
                  dimensions: 1536
                  elementType: float32
                  distanceMetric: cosine
                  normalized: true
                  embeddingModel: openai/text-embedding-3-small
                  embeddingModelVersion: "2024-01-25"
              - name: body_embedding_int8
                logicalType: vector
                logicalTypeOptions:
                  dimensions: 1536
                  elementType: int8
                  distanceMetric: cosine
              - name: body_embedding_float64
                logicalType: vector
                logicalTypeOptions:
                  dimensions: 256
                  elementType: float64
              - name: body_embedding_binary
                logicalType: vector
                logicalTypeOptions:
                  dimensions: 512
                  elementType: binary
        """;
}
