// Inputs:  In1, In2, In3, In4  (object? — cast to the expected type)
// Outputs: Image (Mat?), Out1, Out2, Out3, Out4  (object?)

int i = Convert.ToInt32(In1);
var stats = (Mat)In2;
var x = stats.At<int>(i, 0); // x
var y = stats.At<int>(i, 1); // y
var width = stats.At<int>(i, 2); // width
var height = stats.At<int>(i, 3); // height
Out1 = x + width / 2;
Out2 = y + height / 2;
Out3 = Math.Max(width, height)/10; // radius min
Out4 = Math.Min(width, height)*2; // radius max