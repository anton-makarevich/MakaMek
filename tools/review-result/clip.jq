# Limits are supplied with --slurpfile limits <file>.
# Array elements use the enclosing field name for limit lookup.
def field_name($path):
  if ($path | length) > 1 and ($path[-1] | type) == "number"
  then $path[-2] else $path[-1] end;

def path_label($path):
  reduce $path[] as $segment ("";
    if ($segment | type) == "number"
    then . + "[\($segment)]"
    else . + (if length > 0 then "." else "" end) + $segment end);

def clip($max):
  if type == "string" and length > $max
  then (.[:($max - 1)] | sub("\\s+$"; "")) + "…" else . end;

def clip_plan:
  [ paths(scalars) as $path
    | $limits[0][field_name($path)] as $max
    | select($max != null
             and (getpath($path) | type) == "string"
             and (getpath($path) | length) > $max)
    | {path: $path, label: path_label($path), length: (getpath($path) | length), max: $max} ];

clip_plan as $plan
| {plan: $plan,
   result: (reduce $plan[] as $entry
     (.; setpath($entry.path; (getpath($entry.path) | clip($entry.max)))))}
