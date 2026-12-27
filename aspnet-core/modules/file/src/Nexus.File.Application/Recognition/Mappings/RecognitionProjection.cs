namespace Nexus.File.Recognition;

// 仅在调用方已核准完整字段后投影。本地历史快照和当前配置各自决定有效状态。
internal static class RecognitionProjection
{
    internal static SchemeDraftDto Draft(Guid schemeId, long revision, FilenameScheme scheme) =>
        new SchemeDraftDto(schemeId, revision, scheme.Name,
            scheme.Rules.Select(rule => new FilenameRuleDto(rule.TagId, rule.Pattern)).ToArray(),
            scheme.Conditions.Required, scheme.Conditions.Any, scheme.Conditions.Excluded);

    internal static TagDefinitionDto Definition(TagRecognitionDefinition definition) =>
        new TagDefinitionDto(definition.Meaning, definition.Aliases, definition.Exclusions, definition.PositiveExamples,
            definition.NegativeExamples, definition.Pattern, definition.Cardinality, definition.AllowNewValues,
            definition.UpdatePolicy, definition.ScopeId, definition.Enabled);

    internal static SchemePreviewDto Preview(long revision, string reason, IReadOnlyList<FilenameField> fields) =>
        new SchemePreviewDto(revision, reason, fields.Select(field =>
            new FilenameFieldDto(field.TagId, field.Value, field.Offset, field.Reason)).ToArray());
}
