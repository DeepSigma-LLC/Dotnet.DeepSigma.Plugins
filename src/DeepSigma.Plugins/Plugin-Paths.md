|Path|Needed|Should be optional|Note|
|---|---|---|---|
|Other package reference|Always|No||
|Single plugin loading|Always|No||
|Multiple plugin loading|Sometimes|No||
|Unloading|By request|Yes||
|Hot reload|On request|No|This is a different construct.|

There should be DI, extension methods, and static creation methods.

Design: Have two paths to choose from?
  - ***Simple:*** Load into DI container or assembly. This is the preferred path.
  - ***Advanced:*** Load into plugin manager. This is used for hot reload and other scenarios where DI container is not available.