using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using SchemaForge.EFCore.Generation;
using SchemaForge.EFCore.Import;
using SchemaForge.EFCore.Model;
using Xunit;

namespace SchemaForge.EFCore.Tests;

public class OdcsImporterTests
{
    private const string MinimalYaml = """
        apiVersion: v3.1.0
        kind: DataContract
        schema:
          - name: widgets
            physicalType: table
            properties:
              - name: id
                logicalType: integer
                primaryKey: true
        """;

    [Fact]
    public async Task Import_MapsTablesAndViewsAndSkipsTopics()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml, "Sales");

        Assert.Equal("Sales", document.Namespace);
        Assert.Equal(
            new[] { "customers", "orders", "order_lines", "regions", "stores", "daily_orders" },
            document.Entities.Select(e => e.Name));
    }

    [Fact]
    public async Task Import_MapsTableAndColumnPhysicalNames()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);

        var customers = Entity(document, "customers");
        var orders = Entity(document, "orders");

        Assert.Equal("sales_customers", customers.Table);
        Assert.Equal("sales_orders", orders.Table);
        Assert.Equal(
            "email_address",
            Assert.Single(customers.Properties, p => p.Name == "email").Column);
        Assert.Equal(
            "order_status",
            Assert.Single(orders.Properties, p => p.Name == "status").Column);
    }

    [Fact]
    public async Task Import_MapsPropertyMetadata()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);
        var customers = Entity(document, "customers");
        var orders = Entity(document, "orders");
        var orderLines = Entity(document, "order_lines");

        var customerId = Assert.Single(customers.Properties, p => p.Name == "customer_id");
        Assert.Equal("long", customerId.Type);
        Assert.True(customerId.Required);

        AssertProperty(customers, "email", "string", maxLength: 255);
        AssertProperty(customers, "name", "string", maxLength: 120);

        AssertProperty(orders, "status", "string", maxLength: 30);
        AssertProperty(orders, "order_date", "dateTime");
        AssertProperty(orders, "shipped_at", "dateTimeOffset");
        AssertProperty(orders, "total", "decimal", precision: 18, scale: 2);
        AssertProperty(orders, "weight", "double");
        AssertProperty(orders, "is_priority", "bool");
        AssertProperty(orders, "external_ref", "guid");
        AssertProperty(orders, "payload", "byte[]");
        AssertProperty(orders, "cutoff_time", "string");
        AssertProperty(orders, "tags", "string[]", maxLength: 20);

        var note = Assert.Single(orders.Properties, p => p.Name == "note");
        Assert.False(note.Required);

        AssertProperty(orderLines, "line_no", "int");
        AssertProperty(orderLines, "unit_price", "decimal", precision: 12, scale: 4);
    }

    [Fact]
    public async Task Import_MapsUniquePropertiesToUniqueIndexes()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);

        var customers = Entity(document, "customers");
        var orders = Entity(document, "orders");

        var customerEmail = Assert.Single(customers.Indexes);
        Assert.True(customerEmail.Unique);
        Assert.Equal(new[] { "email" }, customerEmail.Properties);

        var orderStatus = Assert.Single(orders.Indexes);
        Assert.True(orderStatus.Unique);
        Assert.Equal(new[] { "status" }, orderStatus.Properties);
    }

    [Fact]
    public async Task Import_MapsCompositePrimaryKeysInPositionOrder()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);

        var orderLines = Entity(document, "order_lines");
        Assert.Equal(new[] { "order_id", "line_no" }, orderLines.PrimaryKey);

        // regions declares region_code first but position 2; position must win.
        var regions = Entity(document, "regions");
        Assert.Equal(new[] { "country_code", "region_code" }, regions.PrimaryKey);
    }

    [Fact]
    public async Task Import_SynthesizesGuidKeyForViewWithoutKey()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);
        var dailyOrders = Entity(document, "daily_orders");

        Assert.Equal(new[] { "Id" }, dailyOrders.PrimaryKey);
        var id = Assert.Single(dailyOrders.Properties, p => p.Name == "Id");
        Assert.Equal("guid", id.Type);
        Assert.True(id.Required);
    }

    [Fact]
    public async Task Import_PromotesConventionalIdWhenNoKeyIsDeclared()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: legacy
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                  - name: value
                    logicalType: string
            """;

        var document = await OdcsImporter.ImportAsync(yaml);
        var legacy = Assert.Single(document.Entities);

        Assert.Equal(new[] { "id" }, legacy.PrimaryKey);
        Assert.True(Assert.Single(legacy.Properties, p => p.Name == "id").Required);
        Assert.Equal(2, legacy.Properties.Count);
    }

    [Fact]
    public async Task Import_MapsScalarAndCompositeForeignKeys()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml);

        var customers = Entity(document, "customers");
        var orders = Entity(document, "orders");
        var regions = Entity(document, "regions");

        var customerOrders = Assert.Single(customers.Relationships, r => r.Target == "orders");
        Assert.Equal("one-to-many", customerOrders.Type);
        Assert.Equal(new[] { "customer_id" }, customerOrders.ForeignKey);
        Assert.True(customerOrders.Required);
        Assert.Equal("Orders", customerOrders.Navigation);
        Assert.Equal("Customers", customerOrders.InverseNavigation);

        var orderLines = Assert.Single(orders.Relationships, r => r.Target == "order_lines");
        Assert.Equal(new[] { "order_id" }, orderLines.ForeignKey);
        Assert.True(orderLines.Required);

        var regionStores = Assert.Single(regions.Relationships, r => r.Target == "stores");
        Assert.Equal(new[] { "country_code", "region_code" }, regionStores.ForeignKey);
        Assert.True(regionStores.Required);

        // The property-level relationship is declared from the principal (customers) side.
        Assert.DoesNotContain(orders.Relationships, r => r.Target == "customers");
        Assert.Empty(Entity(document, "order_lines").Relationships);
    }

    [Fact]
    public async Task Import_NormalizesCompositeForeignKeyToPrimaryKeyOrder()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.MismatchedCompositeOrderYaml);

        var regions = Entity(document, "regions");
        var relationship = Assert.Single(regions.Relationships);

        // The contract lists region_code before country_code, but country_code is key
        // position 1. EF pairs composite FK columns by position, so the importer must
        // reorder the dependent columns to match the principal key.
        Assert.Equal("stores", relationship.Target);
        Assert.Equal(new[] { "country_code", "region_code" }, relationship.ForeignKey);
    }

    [Fact]
    public async Task Import_FoldsRedundantPropertyRelationshipIntoCompositeForeignKey()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.UpstreamV310RelationalYaml);

        var receivers = Entity(document, "receivers");
        var relationship = Assert.Single(receivers.Relationships);

        // The property-level rcvr_id -> receivers.id relationship only restates the first
        // column of the schema-level composite key. Keeping both makes EF reject the model,
        // because the scalar FK targets only part of the composite key.
        Assert.Equal("tbl", relationship.Target);
        Assert.Equal(new[] { "rcvr_id", "rcvr_cntry_code" }, relationship.ForeignKey);
    }

    [Fact]
    public async Task Import_RejectsForeignKeyToNonKeyColumn()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: customers
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
                  - name: email
                    logicalType: string
                    unique: true
                    required: true
              - name: orders
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
                  - name: customer_email
                    logicalType: string
                    required: true
                    relationships:
                      - to: customers.email
                        type: foreignKey
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(
            () => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("primary key", exception.Message);
        Assert.Contains("alternate-key", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsForeignKeyWithMismatchedTypes()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: parents
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
              - name: children
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
                  - name: parent_id
                    logicalType: string
                    required: true
                    relationships:
                      - to: parents.id
                        type: foreignKey
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(
            () => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("same type", exception.Message);
    }

    [Fact]
    public async Task Import_AcceptsOdcsV32AndMapsEnumMapAndVector()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.V32RelationalYaml);

        var tbl = Entity(document, "tbl");
        var receivers = Entity(document, "receivers");

        // Property-level enum values are string constraints. PDC enums are integer-backed,
        // so importing them as enums would silently change the physical representation.
        AssertProperty(tbl, "rcvr_cntry_code", "string");
        Assert.Empty(document.Enums);

        // PDC has no dictionary or vector type: map becomes JSON text, vector becomes an array.
        AssertProperty(receivers, "receiver_attributes", "string");
        AssertProperty(receivers, "embedding", "float[]");

        var relationship = Assert.Single(receivers.Relationships);
        Assert.Equal(new[] { "rcvr_id", "rcvr_cntry_code" }, relationship.ForeignKey);
    }

    [Fact]
    public async Task Import_ReadsVectorElementTypeFromLogicalTypeOptions()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.UpstreamV320VectorYaml);
        var tickets = Entity(document, "tickets");

        // ODCS v3.2 declares vector options under logicalTypeOptions. The official example
        // must therefore select short[] for int8, and the other element types must select
        // their corresponding CLR arrays rather than falling back to float[].
        AssertProperty(tickets, "body_embedding", "float[]");
        AssertProperty(tickets, "body_embedding_int8", "short[]");
        AssertProperty(tickets, "body_embedding_float64", "double[]");
        AssertProperty(tickets, "body_embedding_binary", "byte[]");
    }

    [Fact]
    public async Task Import_ResolvesFullyQualifiedReferences()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - id: parents_obj
                name: parents
                physicalType: table
                properties:
                  - id: id_prop
                    name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
              - id: children_obj
                name: children
                physicalType: table
                properties:
                  - id: id_prop
                    name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
                  - id: parent_id_prop
                    name: parent_id
                    logicalType: integer
                    required: true
                    relationships:
                      - type: foreignKey
                        to: schema/parents_obj/properties/id_prop
            """;

        var document = await OdcsImporter.ImportAsync(yaml);
        var parents = Entity(document, "parents");
        var relationship = Assert.Single(parents.Relationships);

        Assert.Equal("children", relationship.Target);
        Assert.Equal(new[] { "parent_id" }, relationship.ForeignKey);
    }

    [Fact]
    public async Task Import_ResolvesUpstreamFullyQualifiedReferencesByPropertyName()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.UpstreamV310RelationshipsYaml);

        Assert.Equal(5, document.Entities.Count);
        Assert.Equal(5, document.Entities.Sum(entity => entity.Relationships.Count));

        // Property-level reference /schema/products_obj/properties/id: the property is named
        // `id` and declares no id, so resolution must fall back to the property name.
        var categories = Entity(document, "categories");
        var categoryRelationship = Assert.Single(categories.Relationships);
        Assert.Equal("products", categoryRelationship.Target);
        Assert.Equal(new[] { "category_id" }, categoryRelationship.ForeignKey);

        var customers = Entity(document, "customers");
        var customerRelationship = Assert.Single(customers.Relationships);
        Assert.Equal("orders", customerRelationship.Target);
        Assert.Equal(new[] { "customer_id", "customer_country" }, customerRelationship.ForeignKey);

        // Two references to /schema/products_obj/properties/id: one property-level and one
        // schema-level fully qualified reference from order-items.
        var products = Entity(document, "products");
        Assert.Equal(2, products.Relationships.Count);

        var orderRelationship = Assert.Single(products.Relationships, r => r.Target == "orders");
        Assert.Equal(new[] { "product_id" }, orderRelationship.ForeignKey);

        var orderItemRelationship = Assert.Single(products.Relationships, r => r.Target == "order-items");
        Assert.Equal(new[] { "product_id" }, orderItemRelationship.ForeignKey);

        // The schema-level relationship from order-items is stored on its principal, orders.
        var orders = Entity(document, "orders");
        var orderItemRelationshipOnOrders = Assert.Single(orders.Relationships);
        Assert.Equal("order-items", orderItemRelationshipOnOrders.Target);
        Assert.Equal(new[] { "order_id" }, orderItemRelationshipOnOrders.ForeignKey);
    }

    [Fact]
    public async Task Import_SkipsUnresolvableAndExternalReferences()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: children
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                  - name: missing_parent_id
                    logicalType: integer
                    relationships:
                      - type: foreignKey
                        to: missing_parent.id
                  - name: external_parent_id
                    logicalType: integer
                    relationships:
                      - type: foreignKey
                        to: external.yaml#schema/parents/properties/id
            """;

        var document = await OdcsImporter.ImportAsync(yaml);

        Assert.All(document.Entities, entity => Assert.Empty(entity.Relationships));
    }

    [Fact]
    public async Task Import_MapsLossyScalarTypesAndPhysicalFallbacks()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: samples
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                    required: true
                  - name: text_value
                    logicalType: string
                    logicalTypeOptions: { maxLength: 12 }
                  - name: uuid_value
                    logicalType: string
                    logicalTypeOptions: { format: uuid }
                  - name: binary_value
                    logicalType: string
                    logicalTypeOptions: { format: binary }
                  - name: date_value
                    logicalType: date
                  - name: timestamp_value
                    logicalType: timestamp
                  - name: timestamp_tz_value
                    logicalType: timestamp
                    logicalTypeOptions: { timezone: true }
                  - name: time_value
                    logicalType: time
                  - name: decimal_value
                    logicalType: number
                    physicalType: decimal(9,3)
                  - name: float_value
                    logicalType: number
                    logicalTypeOptions: { format: f32 }
                  - name: double_value
                    logicalType: number
                    logicalTypeOptions: { format: f64 }
                  - name: i8_value
                    logicalType: integer
                    logicalTypeOptions: { format: i8 }
                  - name: u32_value
                    logicalType: integer
                    logicalTypeOptions: { format: u32 }
                  - name: u64_value
                    logicalType: integer
                    logicalTypeOptions: { format: u64 }
                  - name: bool_value
                    logicalType: boolean
                  - name: tags_value
                    logicalType: array
                    items:
                      logicalType: string
                      logicalTypeOptions: { maxLength: 8 }
                  - name: ints_value
                    logicalType: array
                    items:
                      logicalType: integer
                      logicalTypeOptions: { format: i32 }
                  - name: inferred_string
                    physicalType: varchar(64)
                  - name: inferred_long
                    physicalType: bigint
                  - name: inferred_decimal
                    physicalType: numeric(10,2)
            """;

        var document = await OdcsImporter.ImportAsync(yaml);
        var samples = Assert.Single(document.Entities);

        AssertProperty(samples, "text_value", "string", maxLength: 12);
        AssertProperty(samples, "uuid_value", "guid");
        AssertProperty(samples, "binary_value", "byte[]");
        AssertProperty(samples, "date_value", "dateTime");
        AssertProperty(samples, "timestamp_value", "dateTime");
        AssertProperty(samples, "timestamp_tz_value", "dateTimeOffset");
        AssertProperty(samples, "time_value", "string");
        AssertProperty(samples, "decimal_value", "decimal", precision: 9, scale: 3);
        AssertProperty(samples, "float_value", "float");
        AssertProperty(samples, "double_value", "double");
        AssertProperty(samples, "i8_value", "short");
        AssertProperty(samples, "u32_value", "long");
        AssertProperty(samples, "u64_value", "decimal");
        AssertProperty(samples, "bool_value", "bool");
        AssertProperty(samples, "tags_value", "string[]", maxLength: 8);
        AssertProperty(samples, "ints_value", "int[]");
        AssertProperty(samples, "inferred_string", "string", maxLength: 64);
        AssertProperty(samples, "inferred_long", "long");
        AssertProperty(samples, "inferred_decimal", "decimal", precision: 10, scale: 2);
    }

    [Theory]
    [InlineData("v2.2.0")]
    [InlineData("3.1.0")]
    [InlineData("v3.1")]
    [InlineData("v3.3.0")]
    [InlineData("v4.0.0")]
    public async Task Import_RejectsUnsupportedApiVersion(string apiVersion)
    {
        var yaml = $"apiVersion: {apiVersion}\nkind: DataContract\nschema:\n  - name: t\n    physicalType: table\n";

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("apiVersion", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsMissingApiVersion()
    {
        const string yaml = """
            kind: DataContract
            schema:
              - name: t
                physicalType: table
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("apiVersion", exception.Message);
    }

    [Theory]
    [InlineData("kind: NotAContract")]
    [InlineData("kind: datacontract")]
    public async Task Import_RejectsUnsupportedKind(string kindLine)
    {
        var yaml = $"apiVersion: v3.1.0\n{kindLine}\nschema:\n  - name: t\n    physicalType: table\n";

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("kind", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsMissingSchema()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("'schema'", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsEmptySchema()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema: []
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("no schema objects", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsDocumentWithoutRelationalObjects()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: events
                physicalType: topic
                properties:
                  - name: payload
                    logicalType: string
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("no table or view", exception.Message);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("- not\n- a mapping")]
    [InlineData("apiVersion: [unclosed")]
    public async Task Import_RejectsEmptyOrMalformedDocuments(string yaml)
    {
        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("ODCS", exception.Message);
        Assert.DoesNotContain("   at ", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsNestedObjectProperties()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: orders
                physicalType: table
                properties:
                  - name: address
                    logicalType: object
                    properties:
                      - name: street
                        logicalType: string
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("nested object", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsArrayOfObjects()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: orders
                physicalType: table
                properties:
                  - name: lines
                    logicalType: array
                    items:
                      logicalType: object
                      properties:
                        - name: sku
                          logicalType: string
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("arrays of objects", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsNestedArrays()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: orders
                physicalType: table
                properties:
                  - name: matrix
                    logicalType: array
                    items:
                      logicalType: array
                      items:
                        logicalType: integer
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("nested arrays", exception.Message);
    }

    [Fact]
    public async Task Import_UntypedArrayDefaultsToStringArray()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: orders
                physicalType: table
                properties:
                  - name: values
                    logicalType: array
            """;

        var document = await OdcsImporter.ImportAsync(yaml);

        // The JSON Schema makes 'items' optional, so an array without it is valid ODCS.
        // PDC cannot express an untyped collection; use the same string default as an
        // unknown scalar type.
        AssertProperty(Entity(document, "orders"), "values", "string[]");
    }

    [Fact]
    public async Task Import_UpstreamAllDataTypesArrayWithoutItemsIsStringArray()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.UpstreamAllDataTypesYaml);
        var transactions = Entity(document, "transactions_tbl");

        // The upstream all-data-types example declares latest_txns as logicalType: array
        // with only logicalTypeOptions and no items. It previously aborted the whole contract.
        AssertProperty(transactions, "latest_txns", "string[]");

        // Surrounding lossy mappings from the same official example still hold.
        AssertProperty(transactions, "account_id", "string", maxLength: 11);
        AssertProperty(transactions, "txn_timestamp_tz", "dateTimeOffset");
        AssertProperty(transactions, "amount", "float");
        AssertProperty(transactions, "age", "long");
    }

    [Fact]
    public async Task Import_RejectsUnknownLogicalType()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: orders
                physicalType: table
                properties:
                  - name: value
                    logicalType: money
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("logicalType 'money'", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsMismatchedCompositeReferenceCounts()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: parent
                physicalType: table
                properties:
                  - name: a
                    logicalType: integer
                    primaryKey: true
                  - name: b
                    logicalType: integer
              - name: child
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                  - name: a
                    logicalType: integer
                  - name: b
                    logicalType: integer
                relationships:
                  - type: foreignKey
                    from:
                      - child.a
                      - child.b
                    to:
                      - parent.a
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("column(s)", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsUnsupportedReferenceSyntax()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: child
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                  - name: parent_id
                    logicalType: integer
                    relationships:
                      - type: foreignKey
                        to: "not a reference"
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("unsupported reference", exception.Message);
    }

    [Fact]
    public async Task Import_RejectsDuplicatePropertyNames()
    {
        const string yaml = """
            apiVersion: v3.1.0
            kind: DataContract
            schema:
              - name: duplicates
                physicalType: table
                properties:
                  - name: id
                    logicalType: integer
                    primaryKey: true
                  - name: id
                    logicalType: string
            """;

        var exception = await Assert.ThrowsAsync<PdcFormatException>(() => OdcsImporter.ImportAsync(yaml));

        Assert.Contains("Duplicate property name", exception.Message);
    }

    [Fact]
    public async Task ImportFromFile_ReadsOdcsYaml()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "schemaforge-odcs-" + Guid.NewGuid().ToString("N") + ".yaml");

        try
        {
            await File.WriteAllTextAsync(path, MinimalYaml);
            var document = await OdcsImporter.ImportFromFileAsync(path, "Files");

            Assert.Equal("Files", document.Namespace);
            Assert.Equal("widgets", Assert.Single(document.Entities).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ImportFromUrl_DownloadsAndParsesDocument()
    {
        var handler = new StaticHttpMessageHandler(MinimalYaml);
        using var client = new HttpClient(handler);

        var document = await OdcsImporter.ImportFromUrlAsync(
            "https://example.test/contract.odcs.yaml",
            "Remote",
            client);

        Assert.Equal("https://example.test/contract.odcs.yaml", handler.LastRequestUri?.ToString());
        Assert.Equal("widgets", Assert.Single(document.Entities).Name);
    }

    [Fact]
    public async Task ImportFromUrl_RejectsNonHttpUrls()
    {
        await Assert.ThrowsAsync<PdcFormatException>(
            () => OdcsImporter.ImportFromUrlAsync("ftp://example.test/contract.odcs.yaml"));
    }

    [Fact]
    public async Task Import_EndToEnd_GeneratesCompilableModel()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml, "OdcsDemo");

        var result = new EfCoreGenerator(document).Generate();
        var errors = Compile(result.Files.Select(file => file.Content).ToArray());

        Assert.Empty(errors);
    }

    [Fact]
    public async Task Import_EndToEnd_FixtureModelBuildsInEfCore()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.ContractYaml, "OdcsDemo");

        AssertModelBuilds(document);
    }

    [Fact]
    public async Task Import_EndToEnd_UpstreamV310ExampleModelBuildsInEfCore()
    {
        var document = await OdcsImporter.ImportAsync(
            OdcsFixtures.UpstreamV310RelationalYaml,
            "OdcsUpstream");

        AssertModelBuilds(document);
    }

    [Fact]
    public async Task Import_EndToEnd_V32ExampleModelBuildsInEfCore()
    {
        var document = await OdcsImporter.ImportAsync(OdcsFixtures.V32RelationalYaml, "OdcsV32");

        AssertModelBuilds(document);
    }

    [Fact]
    public async Task Import_EndToEnd_UpstreamRelationshipsExampleModelBuildsInEfCore()
    {
        var document = await OdcsImporter.ImportAsync(
            OdcsFixtures.UpstreamV310RelationshipsYaml,
            "OdcsRelationships");

        AssertModelBuilds(document);
    }

    [Fact]
    public async Task Import_EndToEnd_UpstreamAllDataTypesModelBuildsInEfCore()
    {
        var document = await OdcsImporter.ImportAsync(
            OdcsFixtures.UpstreamAllDataTypesYaml,
            "OdcsAllDataTypes");

        AssertModelBuilds(document);
    }

    private static PdcEntity Entity(PdcDocument document, string name)
        => Assert.Single(document.Entities, entity => entity.Name == name);

    private static void AssertProperty(
        PdcEntity entity,
        string name,
        string type,
        int? maxLength = null,
        int? precision = null,
        int? scale = null)
    {
        var property = Assert.Single(entity.Properties, candidate => candidate.Name == name);
        Assert.Equal(type, property.Type);

        if (maxLength is not null)
            Assert.Equal(maxLength, property.MaxLength);
        if (precision is not null)
            Assert.Equal(precision, property.Precision);
        if (scale is not null)
            Assert.Equal(scale, property.Scale);
    }

    private static IReadOnlyList<Diagnostic> Compile(params string[] sources)
        => CreateCompilation(sources).GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

    private static CSharpCompilation CreateCompilation(params string[] sources)
    {
        var references = new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedAssemblies)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                references[path] = MetadataReference.CreateFromFile(path);
        }

        foreach (var assembly in new[]
                 {
                     typeof(System.ComponentModel.DataAnnotations.Schema.ColumnAttribute).Assembly,
                     typeof(DbContext).Assembly,
                     typeof(IndexAttribute).Assembly,
                     typeof(RelationalDatabaseFacadeExtensions).Assembly,
                     typeof(InMemoryDbContextOptionsExtensions).Assembly,
                 })
        {
            references[assembly.Location] = MetadataReference.CreateFromFile(assembly.Location);
        }

        return CSharpCompilation.Create(
            assemblyName: "OdcsGeneratedModel",
            syntaxTrees: sources.Select(source =>
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references: references.Values,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static Assembly CompileToAssembly(params string[] sources)
    {
        var compilation = CreateCompilation(sources);
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        var errors = emit.Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        Assert.True(
            emit.Success,
            "The generated model did not compile:" + Environment.NewLine +
            string.Join(Environment.NewLine, errors));

        return Assembly.Load(stream.ToArray());
    }

    private static void AssertModelBuilds(PdcDocument document)
    {
        var result = new EfCoreGenerator(document).Generate();
        var contextName = NameNormalizer.Identifier(document.DbContextName);

        // Compile a tiny host next to the generated code so the test can construct the
        // generated DbContext with an EF Core provider and force it to build the model.
        var host = $@"
#nullable enable
using Microsoft.EntityFrameworkCore;

namespace {document.Namespace};

public static class OdcsModelHost
{{
    public static DbContext Create()
    {{
        var options = new DbContextOptionsBuilder<{contextName}>()
            .UseInMemoryDatabase(""OdcsModelValidation"")
            .Options;
        return new {contextName}(options);
    }}
}}";

        var assembly = CompileToAssembly(
            result.Files.Select(file => file.Content).Append(host).ToArray());

        var hostType = assembly.GetType(document.Namespace + ".OdcsModelHost", throwOnError: true)!;
        using var context = (DbContext)hostType.GetMethod("Create")!.Invoke(null, null)!;

        // Accessing Model runs EF Core's model validation (candidate keys, FK compatibility,
        // and provider mapping), which a C#-only compile cannot catch.
        _ = context.Model;
    }

    private sealed class StaticHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _content;

        public StaticHttpMessageHandler(string content) => _content = content;

        public Uri? LastRequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(_content),
            });
        }
    }
}
