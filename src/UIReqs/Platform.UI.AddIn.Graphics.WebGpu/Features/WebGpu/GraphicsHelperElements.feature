@needs-webgpu
Feature: The Graphics add-in's elements ModelView and DrawingView
	The Graphics add-in adds two elements beside the framework's own drawing elements, in the same XAML namespace: a
	ModelView shows a glTF model from an application asset, and a DrawingView shows a drawing session. Both take the
	pointer: a drag turns the model, and draws a stroke. They come from another assembly than the framework's elements; a page
	names one namespace for all of them.

	The model is a red square panel that faces the camera, compiled into this test assembly as a .gltf with its side files.
	The drawing is red on its left half.

	Deliberately out of scope: models, clips and skies as such (the add-in's own suite), and display scale.

Scenario: One page holds the elements of both assemblies
	Given the application shows this page:
		"""
		<Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300">
		  <Grid.RowDefinitions><RowDefinition Height="*" /><RowDefinition Height="*" /><RowDefinition Height="*" /></Grid.RowDefinitions>
		  <g:WebGpuRenderView x:Name="view" ClearColor="#FF00FF00" />
		  <g:ModelView x:Name="model" Grid.Row="1" ClearColor="#FF0000FF" AutoPlay="False" AutoOrbit="False" IsOrbitEnabled="True" />
		  <g:DrawingView x:Name="drawing" Grid.Row="2" PlaybackRate="2" IsInputEnabled="False" />
		</Grid>
		"""
	And "model" shows the panel
	And "drawing" shows a drawing that is red on its left half
	Then the region of "view" shows at least 99 percent "#00FF00" within 15000 milliseconds
	And the region of "model" shows at least 10 percent "#FF0000" within 15000 milliseconds
	And the region of "model" contains at least 40 percent "#0000FF"
	And the region of "drawing" shows at least 12 percent "#FF0000" within 5000 milliseconds
	And the ModelLoaded of "model" is raised within 1000 milliseconds

Scenario: A finger turns the model and the page behind does not scroll
	Given the application shows this page:
		"""
		<ScrollViewer x:Name="scroller" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300">
		  <StackPanel><g:ModelView x:Name="model" Height="250" /><Border Height="600" /></StackPanel>
		</ScrollViewer>
		"""
	And "model" shows the panel
	And the region of "model" shows at least 10 percent "#FF0000" within 15000 milliseconds
	When a finger is dragged 60 pixels to the right and 80 up across "model"
	Then the camera of "model" has turned
	And the VerticalOffset of "scroller" is 0

Scenario: A finger draws a stroke and the page behind does not scroll
	Given the application shows this page:
		"""
		<ScrollViewer x:Name="scroller" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300">
		  <StackPanel><g:DrawingView x:Name="drawing" Height="250" /><Border Height="600" /></StackPanel>
		</ScrollViewer>
		"""
	And "drawing" shows a drawing that is red on its left half
	And the region of "drawing" shows at least 30 percent "#FF0000" within 5000 milliseconds
	When a finger is dragged 60 pixels to the right and 80 up across "drawing"
	Then the drawing of "drawing" has 1 stroke
	And the region of "drawing" shows at least 2 percent "#FFFFFF" within 5000 milliseconds
	And the VerticalOffset of "scroller" is 0

Scenario: A drawing plays its time and stands still when it is told to
	Given the application shows this page:
		"""
		<g:DrawingView x:Name="drawing" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300" />
		"""
	And "drawing" shows a drawing that is red on its left half
	Then the time of "drawing" stands still for 300 milliseconds
	When "drawing" is told to play at the rate 2
	Then the time of "drawing" runs at the rate 2 for 600 milliseconds
	And the region of "drawing" shows at least 40 percent "#00FF00" within 5000 milliseconds
	When "drawing" is told to stop
	Then the time of "drawing" stands still for 300 milliseconds

Scenario: A model is back after its element left the page and returned
	Given the application shows this page:
		"""
		<Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300"><g:ModelView x:Name="model" ClearColor="#FF0000FF" /></Grid>
		"""
	And "model" shows the panel
	And the region of "model" shows at least 10 percent "#FF0000" within 15000 milliseconds
	When "model" leaves its page and returns
	Then the region of "model" shows at least 10 percent "#FF0000" within 15000 milliseconds
	And "model" has loaded its model 2 times

Scenario: Without a GPU device a ModelView shows its text
	Given the application shows this page:
		"""
		<g:ModelView x:Name="model" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
		      xmlns:g="using:CodeBrix.Platform.UI.Graphics" Width="300" Height="300" DeviceUnavailableText="No 3D here" />
		"""
	And "model" finds no GPU device
	Then "model" shows the text "No 3D here" within 8000 milliseconds
