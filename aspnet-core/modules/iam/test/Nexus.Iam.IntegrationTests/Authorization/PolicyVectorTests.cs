using System.Text.Json.Nodes;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Authorization;

public sealed class PolicyVectorTests
{
    private readonly JsonNode examples;

    public PolicyVectorTests()
    {
        examples = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData/policy-vectors.json")))!;
    }

    [Fact]
    public void V1_to_V4_owner_or_member_must_be_in_factory_and_only_receive_masked_phone()
    {
        var result = PolicyReader.Read(examples);
        Assert.True(JsonNode.DeepEquals(examples["expected"], result), result.ToJsonString());
        Assert.Equal(["V1", "V2"], result.Select(pair => pair.Key));
        foreach (var row in result)
        {
            Assert.Equal("138****5678", row.Value!["phone"]!.GetValue<string>());
            Assert.Null(row.Value["factory"]);
        }
    }

    [Fact]
    public void V5_to_V8_compare_non_null_values_by_declared_type()
    {
        foreach (var sample in examples["comparisons"]!.AsArray())
        {
            var instance = examples.DeepClone();
            var fields = instance["manifest"]!["resources"]![0]!["fields"]!.AsArray();
            fields.Add(new JsonObject { ["code"] = "sample", ["classification"] = "controlled",
                ["type"] = sample!["fieldType"]!.DeepClone() });
            var plan = instance["decision"]!["plans"]![0]!;
            plan["mandatory"] = sample["condition"]!.DeepClone();
            if (sample["bindings"]?["input"] is { } input)
                plan["bindings"]!["input"] = input.DeepClone();
            foreach (var row in instance["rows"]!.AsObject())
                row.Value!["sample"] = sample["value"]?.DeepClone();
            Assert.Equal(sample["matches"]!.GetValue<bool>(), PolicyReader.Read(instance).ContainsKey("V1"));
            if (sample["fieldType"]!.ToString() == "decimal")
            {
                plan["bindings"]!["input"]!["type"] = "string";
                Assert.Throws<InvalidDataException>(() => PolicyReader.Read(instance));
            }
        }
    }

    [Fact]
    public void V9_reject_the_whole_plan_before_short_circuit_or_reading_any_record()
    {
        foreach (var patch in examples["rejections"]!.AsArray())
        {
            var sample = examples.DeepClone();
            sample["rows"] = new JsonObject();
            var target = sample;
            var path = patch!["path"]!.AsArray();
            foreach (var key in path.SkipLast(1))
                target = target is JsonArray ? target[key!.GetValue<int>()]! : target[key!.ToString()]!;
            target[path.Last()!.ToString()] = patch["value"]!.DeepClone();
            Assert.Throws<InvalidDataException>(() => PolicyReader.Read(sample));
        }
    }

    [Fact]
    public void V9_an_owner_match_does_not_allow_an_unmapped_project_or_an_unavailable_relation()
    {
        var missing = examples.DeepClone();
        missing["rows"]!["V1"]!.AsObject().Remove("projectId");
        Assert.Throws<InvalidDataException>(() => PolicyReader.Read(missing));
        examples.AsObject().Remove("projects");
        Assert.Throws<InvalidDataException>(() => PolicyReader.Read(examples));
    }
}
