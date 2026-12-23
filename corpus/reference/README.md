# Reference workflow (exported from a test environment, anonymized)

`wmref-11-account-create-timed-waits.xaml` is the reference workflow WMREF-11, read from a Dynamics 365 trial environment
used only for testing and made by `DwmLab setup`. It contains **no customer data**: its id is replaced by
`00000011-0000-0000-0000-000000000000` (also in the `x:Class` name); the XAML is otherwise as returned by the environment.
It is the same file as in the `corpus/reference` folder of [XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore).

It covers a wait until "created on + 2 minutes" whose steps contain a second wait ("1 day"): each wait must keep its own
date in the flow.
