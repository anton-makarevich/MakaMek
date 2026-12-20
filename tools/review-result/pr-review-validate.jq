def str($max): type == "string" and length <= $max;
def priority: IN("P0", "P1", "P2", "P3", "P4");
def category:
  IN("correctness", "concurrency", "resource_management",
     "security", "api", "performance", "tests",
     "observability", "maintainability");
[ (if .schema_version != 1 then "schema_version" else empty end),
  (if (.summary | str(300)) then empty else "summary" end),
  (if ((.changes | type) == "array") and ((.changes | length) <= 40)
   then empty else "changes" end),
  (if ((.findings | type) == "array") and ((.findings | length) <= 60)
   then empty else "findings" end),
  (if ((.residual_risks | type) == "array") and ((.residual_risks | length) <= 10)
   then empty else "residual_risks" end),
  (.changes | if type == "array" then to_entries[] else empty end
   | select((.value | type) != "object"
            or ((.value.file | str(300)) | not)
            or ((.value.description | str(300)) | not))
   | "changes[\(.key)]"),
  (.findings | if type == "array" then to_entries[] else empty end
   | select((.value | type) != "object"
            or ((.value.file | str(300)) | not)
            or ((.value.line != null)
                and ((.value.line | type) != "number"))
            or ((.value.priority | priority) | not)
            or ((.value.category | category) | not)
            or ((.value.problem | str(500)) | not)
            or ((.value.impact | str(500)) | not)
            or ((.value.recommendation | str(500)) | not)
            or ((.value.evidence != null)
                and ((.value.evidence | str(300)) | not)))
   | "findings[\(.key)]"),
  (.residual_risks | if type == "array" then to_entries[] else empty end
   | select((.value | str(300)) | not)
   | "residual_risks[\(.key)]")
] | join(", ")
